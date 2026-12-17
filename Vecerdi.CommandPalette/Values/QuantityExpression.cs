using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Vecerdi.CommandPalette.Values;

/// <summary>What an expression was made of, for deciding how to answer it.</summary>
[Flags]
internal enum ExpressionParts {
    None = 0,

    /// <summary>It combines values, so it has something to work out.</summary>
    Operator = 1,

    /// <summary>It has a hexadecimal or binary number.</summary>
    OtherBase = 2,

    /// <summary>One of its numbers has a unit.</summary>
    Unit = 4,
}

/// <summary>
/// The palette's arithmetic, on quantities (#681): numbers that may each carry a unit, <c>+ - * /</c>, parentheses,
/// a leading minus, timecodes and percentages. It replaces a general expression library with the little a
/// conversion needs.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A number is decimal, a whole number in hexadecimal (<c>0xFF</c>) or binary (<c>0b1010</c>), or a timecode
/// (<c>mm:ss</c>, <c>hh:mm:ss</c>, <c>hh:mm:ss:ff</c>), which is a time.</item>
/// <item>A unit follows its number or a closing parenthesis directly, or after one space. A letter anywhere else is
/// never read as a unit.</item>
/// <item>After <c>*</c> or <c>/</c> a unit can stand without a number, as one of it: <c>123 kB/s</c>.
/// <c>per</c> divides, <c>^</c> raises to a power, and <c>pi</c> and <c>tau</c> are numbers.</item>
/// <item><c>+</c> and <c>-</c> need both sides to measure the same thing and answer in the left side's unit.
/// <c>*</c> and <c>/</c> combine units, and a combination with no name of its own is kept as written
/// (<c>MB/s</c>).</item>
/// <item>A percentage added to or taken from a number is that share of the number (<c>150 + 20%</c> is 180), and
/// <c>20% of 150</c> is 30.</item>
/// </list>
/// </remarks>
internal ref struct QuantityExpression {
    private readonly ReadOnlySpan<char> m_Text;
    private readonly Func<string, QuantityUnit?> m_FindUnit;
    private readonly Func<Measure, QuantityUnit?> m_UnitFor;
    private readonly double m_FramesPerSecond;
    private int m_Position;
    private int m_Depth;

    private QuantityExpression(ReadOnlySpan<char> text, Func<string, QuantityUnit?> findUnit, Func<Measure, QuantityUnit?> unitFor, double framesPerSecond) {
        m_Text = text;
        m_FindUnit = findUnit;
        m_UnitFor = unitFor;
        m_FramesPerSecond = framesPerSecond;
        m_Position = 0;
        m_Depth = 0;
        Parts = ExpressionParts.None;
    }

    private ExpressionParts Parts { get; set; }

    /// <summary>Evaluate all of <paramref name="text"/>. False when it isn't an expression, or has no finite value.</summary>
    /// <param name="findUnit">The unit a spelling names, if any.</param>
    /// <param name="unitFor">The unit to show a measure in when a product or quotient comes out as exactly that measure.</param>
    /// <param name="framesPerSecond">The rate the frames field of a timecode counts at.</param>
    public static bool TryEvaluate(
        ReadOnlySpan<char> text, Func<string, QuantityUnit?> findUnit, Func<Measure, QuantityUnit?> unitFor, double framesPerSecond, out Quantity value, out ExpressionParts parts
    ) {
        var expression = new QuantityExpression(text, findUnit, unitFor, framesPerSecond);
        parts = ExpressionParts.None;

        if (!expression.Sum(out value) || !expression.AtEnd || double.IsNaN(value.BaseValue) || double.IsInfinity(value.BaseValue)) return false;

        parts = expression.Parts;
        return true;
    }

    private bool AtEnd {
        get {
            SkipSpaces();
            return m_Position == m_Text.Length;
        }
    }

    private bool Sum(out Quantity value) {
        if (!Product(out value)) return false;

        while (true) {
            int sign;
            if (Take('+')) sign = 1;
            else if (Take('-')) sign = -1;
            else return true;

            if (!Product(out var right)) return false;

            if (right.IsPercent && !value.IsPercent) {
                // "150 + 20%": that share of what it is added to.
                value = new Quantity(value.BaseValue * (1.0 + sign * right.BaseValue), value.Units);
            } else if (value.Measure == right.Measure) {
                value = new Quantity(value.BaseValue + sign * right.BaseValue, value.Units, value.IsPercent && right.IsPercent);
            } else {
                return false;
            }

            Parts |= ExpressionParts.Operator;
        }
    }

    private bool Product(out Quantity value) {
        if (!Atom(out value)) return false;

        while (true) {
            int power;
            if (Take('*')) {
                power = 1;
            } else if (Take('/')) {
                power = -1;
            } else if (value.IsPercent && TakeWord("of")) {
                power = 1;
            } else if (TakeWord("per")) {
                power = -1;
            } else {
                return true;
            }

            if (!Atom(out var right, allowBareUnit: true)) return false;

            var units = value.Units.Concat(right.Units.Select(term => (term.Unit, term.Exponent * power)));
            value = new Quantity(power == 1 ? value.BaseValue * right.BaseValue : value.BaseValue / right.BaseValue, Simplify(units));
            Parts |= ExpressionParts.Operator;
        }
    }

    /// <param name="allowBareUnit">Whether a unit may stand without a number, as one of it: the "s" of "kB/s".</param>
    private bool Atom(out Quantity value, bool allowBareUnit = false) {
        value = default;

        // Nesting is bounded so that a long run of "(" or "-" can't overflow the stack.
        if (++m_Depth > 64) return false;

        try {
            if (Take('-')) {
                if (!Atom(out value)) return false;
                value = new Quantity(-value.BaseValue, value.Units, value.IsPercent);
                return true;
            }

            if (!Primary(out value, allowBareUnit)) return false;

            // Binds tighter than the minus above, and to the right: -2^2 is -4, 2^3^2 is 2^9.
            return !Take('^') || Atom(out var exponent) && Raise(ref value, exponent);
        } finally {
            m_Depth--;
        }
    }

    private bool Primary(out Quantity value, bool allowBareUnit) {
        if (Take('(')) {
            if (!Sum(out value) || !Take(')')) return false;

            // "(1024 * 3) MB": a unit after the parenthesis applies to what is inside, if that is a plain number.
            return !value.Measure.IsNone || value.IsPercent || Unit(ref value);
        }

        if (Number(out value)) return Unit(ref value);

        return allowBareUnit && BareUnit(out value);
    }

    /// <summary>A unit on its own, as one of it.</summary>
    private bool BareUnit(out Quantity value) {
        value = default;
        SkipSpaces();

        var end = m_Position;
        while (end < m_Text.Length && (char.IsLetter(m_Text[end]) || m_Text[end] == '°')) end++;
        if (end == m_Position || m_FindUnit(m_Text[m_Position..end].ToString()) is not { } unit) return false;

        m_Position = end;
        Parts |= ExpressionParts.Unit;
        value = new Quantity(unit.Factor(), [(unit, 1)]);
        return true;
    }

    /// <summary>Raise to a plain number; a quantity with units only to a small whole power, which its units take too.</summary>
    private bool Raise(ref Quantity value, Quantity exponent) {
        if (!exponent.Measure.IsNone || exponent.IsPercent || value.IsPercent) return false;

        var power = exponent.BaseValue;
        if (value.Units.Count == 0) {
            value = new Quantity(Math.Pow(value.BaseValue, power), []);
        } else {
            if (power != Math.Round(power) || Math.Abs(power) > 6.0) return false;

            var whole = (int)power;
            value = new Quantity(Math.Pow(value.BaseValue, whole), whole == 0 ? [] : value.Units.Select(term => (term.Unit, term.Exponent * whole)).ToList());
        }

        Parts |= ExpressionParts.Operator;
        return true;
    }

    private bool Number(out Quantity value) {
        value = default;
        SkipSpaces();
        var rest = m_Text[m_Position..];

        // "0x" or "0b" followed by digits of that base. Without digits it is a plain zero and whatever follows it
        // ("0b" is zero bytes).
        if (rest.Length > 2 && rest[0] == '0' && (rest[1] is 'x' or 'X' or 'b' or 'B') && DigitValue(rest[2], rest[1] is 'x' or 'X') >= 0) {
            var isHex = rest[1] is 'x' or 'X';
            var length = 2;
            long whole = 0;
            while (length < rest.Length && DigitValue(rest[length], isHex) is var digit and >= 0) {
                if (whole > long.MaxValue / 16) return false;
                whole = whole * (isHex ? 16 : 2) + digit;
                length++;
            }

            m_Position += length;
            Parts |= ExpressionParts.OtherBase;
            value = new Quantity(whole, []);
            return true;
        }

        if (Timecode(rest, out value)) return true;

        foreach (var (name, constant) in new[] { ("pi", Math.PI), ("tau", Math.PI * 2.0) }) {
            if (!rest.StartsWith(name, StringComparison.OrdinalIgnoreCase) || rest.Length > name.Length && char.IsLetterOrDigit(rest[name.Length])) continue;

            m_Position += name.Length;
            value = new Quantity(constant, []);
            return true;
        }

        var end = 0;
        var seenPoint = false;
        while (end < rest.Length && (char.IsDigit(rest[end]) || rest[end] == '.' && !seenPoint)) {
            seenPoint |= rest[end] == '.';
            end++;
        }

        if (end == 0 || !double.TryParse(rest[..end], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return false;

        m_Position += end;
        value = new Quantity(number, []);
        return true;
    }

    /// <summary>mm:ss, hh:mm:ss or hh:mm:ss:ff, as a time in seconds.</summary>
    private bool Timecode(ReadOnlySpan<char> rest, out Quantity value) {
        value = default;

        Span<double> fields = stackalloc double[4];
        var count = 0;
        var position = 0;
        while (count < 4) {
            var start = position;
            while (position < rest.Length && char.IsDigit(rest[position])) position++;

            // Every field after the first has exactly two digits.
            if (position == start || count > 0 && position - start != 2) return false;

            fields[count++] = double.Parse(rest[start..position], NumberStyles.None, CultureInfo.InvariantCulture);
            if (position >= rest.Length || rest[position] != ':') break;

            position++;
        }

        if (count < 2 || position < rest.Length && (char.IsDigit(rest[position]) || rest[position] == ':')) return false;
        if (m_FindUnit("s") is not { } seconds) return false;

        var total = count switch {
            2 => fields[0] * 60.0 + fields[1],
            3 => fields[0] * 3600.0 + fields[1] * 60.0 + fields[2],
            _ => fields[0] * 3600.0 + fields[1] * 60.0 + fields[2] + fields[3] / m_FramesPerSecond,
        };

        m_Position += position;
        Parts |= ExpressionParts.Unit;
        value = new Quantity(total * seconds.Factor(), [(seconds, 1)]);
        return true;
    }

    /// <summary>
    /// Read a unit, if one follows directly or after one space, and apply it to <paramref name="value"/>. False only
    /// when letters are attached to the number and aren't a unit.
    /// </summary>
    private bool Unit(ref Quantity value) {
        var start = m_Position;
        var spaced = start < m_Text.Length && m_Text[start] == ' ';
        if (spaced) start++;

        if (start < m_Text.Length && m_Text[start] == '%') {
            if (!value.Measure.IsNone || value.IsPercent) return false;

            m_Position = start + 1;
            value = new Quantity(value.BaseValue / 100.0, [], isPercent: true);
            return true;
        }

        var end = start;
        while (end < m_Text.Length && (char.IsLetter(m_Text[end]) || m_Text[end] == '°')) end++;
        if (end == start) return true;

        if (m_FindUnit(m_Text[start..end].ToString()) is not { } unit) {
            // After a space the word may be the next operator ("20% of 150"); attached to the number it is a mistake.
            return spaced;
        }

        m_Position = end;
        Parts |= ExpressionParts.Unit;
        value = new Quantity(value.BaseValue * unit.Factor(), [(unit, 1)]);
        return true;
    }

    /// <summary>
    /// The units of a product or quotient: each unit once with its powers added up, units of the same measure folded
    /// into the first of them (rem and px), and, when what is left measures exactly one named thing, that thing's
    /// unit (seconds times frames per second is frames).
    /// </summary>
    private readonly IReadOnlyList<(QuantityUnit Unit, int Exponent)> Simplify(IEnumerable<(QuantityUnit Unit, int Exponent)> units) {
        var merged = new List<(QuantityUnit Unit, int Exponent)>();
        foreach (var (unit, exponent) in units) {
            var index = merged.FindIndex(term => term.Unit.Measure == unit.Measure);
            if (index < 0) merged.Add((unit, exponent));
            else merged[index] = (merged[index].Unit, merged[index].Exponent + exponent);
        }

        merged.RemoveAll(term => term.Exponent == 0);
        if (merged.Count <= 1) return merged;

        var measure = merged.Aggregate(default(Measure), (total, term) => total * term.Unit.Measure.Power(term.Exponent));
        if (measure.IsNone) return [];

        return m_UnitFor(measure) is { } named ? [(named, 1)] : merged;
    }

    private static int DigitValue(char c, bool isHex) => c switch {
        '0' or '1' => c - '0',
        >= '2' and <= '9' when isHex => c - '0',
        >= 'a' and <= 'f' when isHex => c - 'a' + 10,
        >= 'A' and <= 'F' when isHex => c - 'A' + 10,
        _ => -1,
    };

    private bool Take(char c) {
        SkipSpaces();
        if (m_Position >= m_Text.Length || m_Text[m_Position] != c) return false;

        m_Position++;
        return true;
    }

    private bool TakeWord(string word) {
        SkipSpaces();
        var rest = m_Text[m_Position..];
        if (!rest.StartsWith(word, StringComparison.OrdinalIgnoreCase) || rest.Length > word.Length && char.IsLetterOrDigit(rest[word.Length])) return false;

        m_Position += word.Length;
        return true;
    }

    private void SkipSpaces() {
        while (m_Position < m_Text.Length && m_Text[m_Position] == ' ') m_Position++;
    }
}

using System;
using System.Globalization;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// The palette's arithmetic: numbers, <c>+ - * /</c>, parentheses and a leading minus. Numbers are decimal, or whole
/// numbers in hexadecimal (<c>0xFF</c>) or binary (<c>0b1010</c>). That is all a unit conversion needs
/// (<c>1920/16 px to rem</c>), and it replaces a general expression library.
/// </summary>
public static class Arithmetic {
    /// <summary>What an expression was made of, for deciding whether it is worth answering.</summary>
    [Flags]
    public enum Parts {
        None = 0,

        /// <summary>It combines numbers, so it has something to work out.</summary>
        Operator = 1,

        /// <summary>It has a hexadecimal or binary number.</summary>
        OtherBase = 2,
    }

    /// <summary>Evaluate all of <paramref name="text"/>. False when it isn't an expression or doesn't have a finite value.</summary>
    public static bool TryEvaluate(ReadOnlySpan<char> text, out double value, out Parts parts) {
        var parser = new Parser(text);
        value = 0.0;
        parts = Parts.None;

        if (!parser.Sum(out value) || !parser.AtEnd || double.IsNaN(value) || double.IsInfinity(value)) return false;

        parts = parser.Seen;
        return true;
    }

    private ref struct Parser {
        private readonly ReadOnlySpan<char> m_Text;
        private int m_Position;
        private int m_Depth;

        public Parser(ReadOnlySpan<char> text) {
            m_Text = text;
            m_Position = 0;
            m_Depth = 0;
            Seen = Parts.None;
        }

        public Parts Seen { get; private set; }

        public bool AtEnd {
            get {
                SkipSpaces();
                return m_Position == m_Text.Length;
            }
        }

        public bool Sum(out double value) {
            if (!Product(out value)) return false;

            while (true) {
                if (Take('+')) {
                    if (!Product(out var right)) return false;
                    value += right;
                } else if (Take('-')) {
                    if (!Product(out var right)) return false;
                    value -= right;
                } else {
                    return true;
                }

                Seen |= Parts.Operator;
            }
        }

        private bool Product(out double value) {
            if (!Atom(out value)) return false;

            while (true) {
                if (Take('*')) {
                    if (!Atom(out var right)) return false;
                    value *= right;
                } else if (Take('/')) {
                    if (!Atom(out var right)) return false;
                    value /= right;
                } else {
                    return true;
                }

                Seen |= Parts.Operator;
            }
        }

        private bool Atom(out double value) {
            value = 0.0;

            // Nesting is bounded so that a long run of "(" or "-" can't overflow the stack.
            if (++m_Depth > 64) return false;

            try {
                if (Take('-')) {
                    if (!Atom(out value)) return false;
                    value = -value;
                    return true;
                }

                if (Take('(')) return Sum(out value) && Take(')');

                return Number(out value);
            } finally {
                m_Depth--;
            }
        }

        private bool Number(out double value) {
            value = 0.0;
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
                Seen |= Parts.OtherBase;
                value = whole;
                return true;
            }

            var end = 0;
            var seenPoint = false;
            while (end < rest.Length && (char.IsDigit(rest[end]) || rest[end] == '.' && !seenPoint)) {
                seenPoint |= rest[end] == '.';
                end++;
            }

            if (end == 0 || !double.TryParse(rest[..end], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)) return false;

            m_Position += end;
            return true;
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

        private void SkipSpaces() {
            while (m_Position < m_Text.Length && m_Text[m_Position] == ' ') m_Position++;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// Answers arithmetic on numbers and quantities: <c>2*(3+4.5)</c>, <c>16px</c>, <c>1920/16 px to rem</c>,
/// <c>10s * 60fps</c>, <c>4 * 01:30</c>, <c>100 MB / 10 s</c>, <c>150 + 20%</c>. Also numbers in other bases
/// (<c>0xFF</c>, <c>255 to bin</c>), percentages and decibels. The arithmetic itself is
/// <see cref="QuantityExpression"/>; this decides what unit to answer in and how to show it.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class QuantityProvider : IPaletteValueProvider {
    private const string Section = "Calculator";

    private static readonly Regex s_Target = new(@"^(?<left>.+?)\s+(?:to|in|as)\s+(?<target>\S+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Rate = new(@"^(?<left>.+?)\s+(?:at|@)\s*(?<rate>\d*\.?\d+)\s*fps$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Timecode = new(@"^\d+:\d{2}(?::\d{2}){0,2}$", RegexOptions.CultureInvariant);
    private static readonly Regex s_TrailingUnit = new(@"^(?<left>.*[^\s\p{L}°])\s+(?<unit>[\p{L}°]+)$", RegexOptions.CultureInvariant);

    private readonly Dictionary<string, QuantityUnit> m_Units = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<QuantityUnit> m_UnitList = [];
    private readonly Func<double> m_FramesPerSecond;
    private readonly QuantityUnit m_Seconds;
    private readonly QuantityUnit m_Frames;

    /// <param name="pixelsPerRem">How many pixels one rem is.</param>
    /// <param name="framesPerSecond">The frame rate that frames convert to time at, unless the query names one.</param>
    public QuantityProvider(Func<double> pixelsPerRem, Func<double> framesPerSecond) {
        m_FramesPerSecond = framesPerSecond;

        // Lengths, in pixels. "tw" is Tailwind's spacing step, a quarter rem.
        Add(new QuantityUnit("px", "Pixels", Measure.OfLength, () => 1.0, "rem", Attached: true));
        Add(new QuantityUnit("rem", "Rem", Measure.OfLength, pixelsPerRem, "px", Attached: true));
        Add(new QuantityUnit("tw", "Tailwind spacing", Measure.OfLength, () => pixelsPerRem() / 4.0, "px", Attached: true));

        // Times, in milliseconds.
        Add(new QuantityUnit("ms", "Milliseconds", Measure.OfTime, () => 1.0, "fps"));
        m_Seconds = Add(new QuantityUnit("s", "Seconds", Measure.OfTime, () => 1000.0, "ms"), "sec");
        Add(new QuantityUnit("min", "Minutes", Measure.OfTime, () => 60_000.0, "s"));
        Add(new QuantityUnit("h", "Hours", Measure.OfTime, () => 3_600_000.0, "min"), "hr", "hour", "hours");
        Add(new QuantityUnit("µs", "Microseconds", Measure.OfTime, () => 0.001, "ms"), "us", "μs");
        Add(new QuantityUnit("ns", "Nanoseconds", Measure.OfTime, () => 0.000_001, "ms"));

        // Frames are a count, and a frame rate is frames per time (here, per millisecond).
        m_Frames = Add(new QuantityUnit("frames", "Frames", Measure.OfFrames, () => 1.0, "ms"), "frame", "f");
        Add(new QuantityUnit("fps", "Frames per second", Measure.OfFrameRate, () => 0.001, "ms"));

        // Angles, in degrees.
        Add(new QuantityUnit("deg", "Degrees", Measure.OfAngle, () => 1.0, "rad"), "°");
        Add(new QuantityUnit("rad", "Radians", Measure.OfAngle, () => 180.0 / Math.PI, "deg"));
        Add(new QuantityUnit("turn", "Turns", Measure.OfAngle, () => 360.0, "deg"), "turns");

        // Sizes, in bytes.
        Add(new QuantityUnit("B", "Bytes", Measure.OfData, () => 1.0, "KiB"), "bytes", "byte");
        Add(new QuantityUnit("kB", "Kilobytes", Measure.OfData, () => 1e3, "KiB"));
        Add(new QuantityUnit("MB", "Megabytes", Measure.OfData, () => 1e6, "MiB"));
        Add(new QuantityUnit("GB", "Gigabytes", Measure.OfData, () => 1e9, "GiB"));
        Add(new QuantityUnit("KiB", "Kibibytes", Measure.OfData, () => 1024.0, "kB"));
        Add(new QuantityUnit("MiB", "Mebibytes", Measure.OfData, () => 1024.0 * 1024.0, "MB"));
        Add(new QuantityUnit("GiB", "Gibibytes", Measure.OfData, () => 1024.0 * 1024.0 * 1024.0, "GB"));
        Add(new QuantityUnit("TB", "Terabytes", Measure.OfData, () => 1e12, "GiB"));
        Add(new QuantityUnit("TiB", "Tebibytes", Measure.OfData, () => 1024.0 * 1024.0 * 1024.0 * 1024.0, "GB"));

        // Bits, spelled out: unit names ignore case, so "Mb" could not be told from "MB".
        Add(new QuantityUnit("bit", "Bits", Measure.OfData, () => 0.125, "B"), "bits");
        Add(new QuantityUnit("kbit", "Kilobits", Measure.OfData, () => 125.0, "kB"));
        Add(new QuantityUnit("Mbit", "Megabits", Measure.OfData, () => 125_000.0, "MB"));
        Add(new QuantityUnit("Gbit", "Gigabits", Measure.OfData, () => 125_000_000.0, "GB"));

        // Bit rates, in bytes per millisecond.
        var dataRate = Measure.OfData / Measure.OfTime;
        Add(new QuantityUnit("kbps", "Kilobits per second", dataRate, () => 0.125));
        Add(new QuantityUnit("Mbps", "Megabits per second", dataRate, () => 125.0));
        Add(new QuantityUnit("Gbps", "Gigabits per second", dataRate, () => 125_000.0));
    }

    private QuantityUnit Add(QuantityUnit unit, params string[] otherSpellings) {
        m_UnitList.Add(unit);
        m_Units[unit.Symbol] = unit;
        foreach (var spelling in otherSpellings) m_Units[spelling] = unit;
        return unit;
    }

    private QuantityUnit? FindUnit(string spelling) => m_Units.GetValueOrDefault(spelling);

    /// <summary>The unit a product or quotient is shown in when it measures exactly this: seconds for a time, else the first unit listed for the measure.</summary>
    /// <remarks>Only the base measures and the frame rate have one: megabytes over seconds stays "MB/s", it doesn't become kilobits per second.</remarks>
    private QuantityUnit? UnitFor(Measure measure) {
        if (measure == Measure.OfTime) return m_Seconds;

        var named = measure == Measure.OfLength || measure == Measure.OfAngle || measure == Measure.OfData || measure == Measure.OfFrames || measure == Measure.OfFrameRate;
        return named ? m_UnitList.First(unit => unit.Measure == measure) : null;
    }

    public PaletteValue? TryEvaluate(string query) {
        query = query.Trim();
        if (query.Length == 0) return null;

        // "... at 24 fps": the frame rate for this one query.
        var rateMatch = s_Rate.Match(query);
        var hasRate = rateMatch.Success;
        var framesPerSecond = m_FramesPerSecond();
        var text = query;
        if (hasRate) {
            text = rateMatch.Groups["left"].Value;
            framesPerSecond = double.Parse(rateMatch.Groups["rate"].Value, CultureInfo.InvariantCulture);
            if (framesPerSecond <= 0.0) return null;
        }

        if (!hasRate && s_Timecode.IsMatch(text)) return Timecode(query, framesPerSecond);

        var targetMatch = s_Target.Match(text);
        var left = targetMatch.Success ? targetMatch.Groups["left"].Value : text;
        var target = targetMatch.Success ? targetMatch.Groups["target"].Value : null;

        if (left.EndsWith("db", StringComparison.OrdinalIgnoreCase) && !hasRate && target is null or "linear"
            && Evaluate(left.AsSpan(0, left.Length - 2), framesPerSecond, out var decibels, out _) && decibels.Measure.IsNone && !decibels.IsPercent) {
            return Decibels(query, decibels.BaseValue);
        }

        if (!EvaluateWithTrailingUnit(left, framesPerSecond, out var value, out var parts)) return null;

        if (value.IsPercent) return target is null && !hasRate ? Percent(query, value.BaseValue * 100.0) : null;
        if (value.Measure.IsNone) return hasRate ? null : Plain(query, left, value.BaseValue, parts, target);

        return Answer(query, value, parts, target, hasRate, framesPerSecond);
    }

    private bool Evaluate(ReadOnlySpan<char> text, double framesPerSecond, out Quantity value, out ExpressionParts parts) =>
        QuantityExpression.TryEvaluate(text, FindUnit, UnitFor, framesPerSecond, out value, out parts);

    /// <summary>
    /// Evaluate, reading a lone unit at the very end after a space as the unit of the whole expression:
    /// <c>1920/16 px</c> is 120 pixels, not 1920 divided by 16 pixels.
    /// </summary>
    private bool EvaluateWithTrailingUnit(string text, double framesPerSecond, out Quantity value, out ExpressionParts parts) {
        var trailing = s_TrailingUnit.Match(text);
        if (trailing.Success && FindUnit(trailing.Groups["unit"].Value) is { } unit
            && Evaluate(trailing.Groups["left"].Value, framesPerSecond, out var whole, out parts)
            && parts.HasFlag(ExpressionParts.Operator) && !parts.HasFlag(ExpressionParts.Unit) && !whole.IsPercent) {
            value = new Quantity(whole.BaseValue * unit.Factor(), [(unit, 1)]);
            parts |= ExpressionParts.Unit;
            return true;
        }

        return Evaluate(text, framesPerSecond, out value, out parts);
    }

    // --- Quantities ---

    private PaletteValue? Answer(string query, Quantity value, ExpressionParts parts, string? target, bool hasRate, double framesPerSecond) {
        var lone = !parts.HasFlag(ExpressionParts.Operator) ? value.SingleUnit : null;

        // What to answer in: the unit asked for; else, at a named frame rate, frames for a time and seconds for
        // frames; else a lone value's usual counterpart (16px in rem); else the unit the arithmetic came out in.
        QuantityUnit? to = null;
        if (target is not null) {
            if (!m_Units.TryGetValue(target, out to)) return InComposedUnit(query, value, target);
        } else if (hasRate && value.Measure == Measure.OfTime) {
            to = m_Frames;
        } else if (hasRate && value.Measure == Measure.OfFrames) {
            to = m_Seconds;
        } else if (lone?.DefaultTarget is { } usual) {
            to = m_Units[usual];
        }

        var asked = target is not null || hasRate;
        var input = lone is not null && !asked ? Show(value.Value, lone) : query;
        var inputLabel = lone is not null && !asked ? lone.Name : "Expression";

        if (to is null) {
            // No unit to convert to: the result as it came out, units and all.
            var shown = value.SingleUnit is { } own ? Show(value.Value, own) : $"{Format(value.Value)} {value.Symbol}";
            return new PaletteValue(Section, input, inputLabel, shown, value.SingleUnit?.Name ?? "Result") { Forms = Forms(value, value.SingleUnit, null, framesPerSecond) };
        }

        if (Convert(value, to, framesPerSecond) is not { } answer) return null;

        return new PaletteValue(Section, input, inputLabel, Show(answer, to), to.Name) {
            // When the unit was asked for, the value in its own unit is worth a row too ("01:30 at 24 fps" in seconds).
            Forms = Forms(value, asked ? null : lone, to, framesPerSecond, answer),
        };
    }

    /// <summary>
    /// <paramref name="value"/> in <paramref name="to"/>, or null when they don't measure the same thing. Frames and
    /// time convert through the frame rate, and a duration and a rate are each other's reciprocal (16.667 ms is
    /// 60 fps).
    /// </summary>
    private static double? Convert(Quantity value, QuantityUnit to, double framesPerSecond) {
        var from = value.Measure;
        var framesPerMillisecond = framesPerSecond / 1000.0;

        double inBase;
        if (from == to.Measure) inBase = value.BaseValue;
        else if (from == Measure.OfTime && to.Measure == Measure.OfFrames) inBase = value.BaseValue * framesPerMillisecond;
        else if (from == Measure.OfFrames && to.Measure == Measure.OfTime) inBase = value.BaseValue / framesPerMillisecond;
        else if (from == Measure.OfTime && to.Measure == Measure.OfFrameRate || from == Measure.OfFrameRate && to.Measure == Measure.OfTime) inBase = 1.0 / value.BaseValue;
        else return null;

        var result = inBase / to.Factor();
        return double.IsNaN(result) || double.IsInfinity(result) ? null : result;
    }

    /// <summary>
    /// The answer in a unit made of several, written with <c>/</c> and <c>*</c> and no spaces: <c>MB/s</c>,
    /// <c>px/s</c>, <c>px*px</c>. Everything after the first <c>/</c> divides.
    /// </summary>
    private PaletteValue? InComposedUnit(string query, Quantity value, string target) {
        var units = new List<(QuantityUnit Unit, int Exponent)>();
        var exponent = 1;
        var start = 0;
        for (var i = 0; i <= target.Length; i++) {
            if (i < target.Length && target[i] is not ('/' or '*' or '·')) continue;
            if (!m_Units.TryGetValue(target[start..i], out var unit)) return null;

            // The same unit twice is that unit squared ("px*px").
            var same = units.FindIndex(term => term.Unit == unit);
            if (same < 0) units.Add((unit, exponent));
            else units[same] = (unit, units[same].Exponent + exponent);

            if (i < target.Length && target[i] == '/') exponent = -1;
            start = i + 1;
        }

        units.RemoveAll(term => term.Exponent == 0);
        var wanted = new Quantity(1.0, units);
        if (units.Count == 0 || wanted.Measure != value.Measure) return null;

        // A quantity of one in the wanted units, in base units, is how many base units one of them is.
        var answer = new Quantity(value.BaseValue, units);
        return new PaletteValue(Section, query, "Expression", $"{Format(answer.Value)} {wanted.Symbol}", "Result") { Forms = [("number", Format(answer.Value))] };
    }

    /// <summary>The copy rows under a quantity: the bare number, and the same quantity in the other units of its measure.</summary>
    private List<(string, string)> Forms(Quantity value, QuantityUnit? from, QuantityUnit? to, double framesPerSecond, double? answer = null) {
        var forms = new List<(string, string)> { ("number", Format(answer ?? value.Value)) };
        var measure = value.Measure;
        foreach (var other in m_UnitList.Where(unit => unit.Measure == measure && unit != from && unit != to).Take(4)) {
            if (Convert(value, other, framesPerSecond) is { } converted) forms.Add((other.Name.ToLowerInvariant(), Show(converted, other)));
        }

        return forms;
    }

    private static string Show(double value, QuantityUnit unit) => unit.Attached ? Format(value) + unit.Symbol : $"{Format(value)} {unit.Symbol}";

    // --- Plain numbers ---

    private static PaletteValue? Plain(string query, string expression, double value, ExpressionParts parts, string? target) {
        var whole = Math.Abs(value - Math.Round(value)) < 1e-9 && Math.Abs(value) < 1e15 ? (long?)Math.Round(value) : null;

        switch (target?.ToLowerInvariant()) {
            case "hex" when whole is { } n:
                return new PaletteValue(Section, query, "Expression", Hex(n), "Hexadecimal") { Forms = [("decimal", Format(value)), ("binary", Binary(n))] };
            case "bin" or "binary" when whole is { } n:
                return new PaletteValue(Section, query, "Expression", Binary(n), "Binary") { Forms = [("decimal", Format(value)), ("hexadecimal", Hex(n))] };
            case "dec" or "decimal":
                return new PaletteValue(Section, query, "Expression", Format(value), "Decimal");
            case "%":
                return new PaletteValue(Section, query, "Expression", Format(value * 100.0) + "%", "Percent");
            case "db" when value > 0.0:
                return new PaletteValue(Section, query, "Expression", $"{Format(20.0 * Math.Log10(value))} dB", "Decibels");
            case not null:
                return null;
        }

        // A bare decimal number isn't a question. Something to work out, or a number in another base, is.
        if (!parts.HasFlag(ExpressionParts.Operator) && !parts.HasFlag(ExpressionParts.OtherBase)) return null;

        var forms = new List<(string, string)>();
        if (whole is { } integer && parts.HasFlag(ExpressionParts.OtherBase)) {
            forms.Add(("hexadecimal", Hex(integer)));
            forms.Add(("binary", Binary(integer)));
        }

        var worked = parts.HasFlag(ExpressionParts.Operator);
        return new PaletteValue(Section, expression, worked ? "Expression" : "Number", Format(value), worked ? "Result" : "Decimal") { Forms = forms };
    }

    private static string Hex(long value) => value < 0 ? "-0x" + (-value).ToString("X", CultureInfo.InvariantCulture) : "0x" + value.ToString("X", CultureInfo.InvariantCulture);
    private static string Binary(long value) => value < 0 ? "-0b" + System.Convert.ToString(-value, 2) : "0b" + System.Convert.ToString(value, 2);

    // --- Percentages, decibels, timecodes ---

    /// <summary>80% as a fraction, and as a byte for a colour or alpha channel.</summary>
    private static PaletteValue Percent(string query, double percent) =>
        new(Section, query, "Percent", Format(percent / 100.0), "Fraction") { Forms = [("0 to 255", Format(Math.Round(percent / 100.0 * 255.0)))] };

    /// <summary>A level in decibels as the linear volume an audio source or mixer takes.</summary>
    private static PaletteValue Decibels(string query, double decibels) =>
        new(Section, query, "Decibels", Format(Math.Pow(10.0, decibels / 20.0)), "Linear volume");

    /// <summary>A timecode on its own, as seconds, with the frame count at the configured rate.</summary>
    private PaletteValue? Timecode(string query, double framesPerSecond) {
        if (!Evaluate(query, framesPerSecond, out var time, out _)) return null;

        var seconds = time.BaseValue / 1000.0;
        return new PaletteValue(Section, query, query.Count(c => c == ':') == 3 ? "Timecode with frames" : "Timecode", $"{Format(seconds)} s", "Seconds") {
            Forms = [($"frames at {Format(framesPerSecond)} fps", Format(Math.Round(seconds * framesPerSecond))), ("milliseconds", $"{Format(seconds * 1000.0)} ms")],
        };
    }

    /// <summary>Up to six decimals, without trailing zeros or an exponent.</summary>
    internal static string Format(double value) {
        var text = Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
}

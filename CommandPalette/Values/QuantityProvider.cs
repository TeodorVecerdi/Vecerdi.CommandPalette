using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// Answers a number with a unit, optionally converted (<c>16px</c>, <c>1920/16 px to rem</c>, <c>90 frames in ms</c>),
/// plain arithmetic (<c>2*(3+4.5)</c>), numbers in other bases (<c>0xFF</c>, <c>255 to bin</c>), percentages,
/// decibels and timecodes.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class QuantityProvider : IPaletteValueProvider {
    private const string Section = "Calculator";

    /// <summary>A unit: what it is called, what it measures, and how many of that dimension's base unit one of it is.</summary>
    private sealed record Unit(string Symbol, string Name, string Dimension, Func<double> Factor, string? DefaultTarget = null, bool Attached = false);

    private static readonly Regex s_Target = new(@"^(?<left>.+?)\s+(?:to|in|as)\s+(?<target>\S+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Timecode = new(@"^(?<a>\d+):(?<b>\d{2})(?::(?<c>\d{2}))?(?::(?<d>\d{2}))?$", RegexOptions.CultureInvariant);

    private readonly Dictionary<string, Unit> m_Units = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<double> m_FramesPerSecond;

    /// <param name="pixelsPerRem">How many pixels one rem is.</param>
    /// <param name="framesPerSecond">The frame rate that frames convert at.</param>
    public QuantityProvider(Func<double> pixelsPerRem, Func<double> framesPerSecond) {
        m_FramesPerSecond = framesPerSecond;

        // Lengths, in pixels. "tw" is Tailwind's spacing step, a quarter rem.
        Add(new Unit("px", "Pixels", "length", () => 1.0, "rem", Attached: true));
        Add(new Unit("rem", "Rem", "length", pixelsPerRem, "px", Attached: true));
        Add(new Unit("tw", "Tailwind spacing", "length", () => pixelsPerRem() / 4.0, "px", Attached: true));

        // Times, in milliseconds. Frames per second is not a factor of this dimension; see Convert.
        Add(new Unit("ms", "Milliseconds", "time", () => 1.0, "fps"));
        Add(new Unit("s", "Seconds", "time", () => 1000.0, "ms"), "sec");
        Add(new Unit("min", "Minutes", "time", () => 60_000.0, "s"));
        Add(new Unit("frames", "Frames", "time", () => 1000.0 / framesPerSecond(), "ms"), "frame", "f");
        Add(new Unit("fps", "Frames per second", "time", () => 1.0, "ms"));

        // Angles, in degrees.
        Add(new Unit("deg", "Degrees", "angle", () => 1.0, "rad"), "°");
        Add(new Unit("rad", "Radians", "angle", () => 180.0 / Math.PI, "deg"));
        Add(new Unit("turn", "Turns", "angle", () => 360.0, "deg"), "turns");

        // Sizes, in bytes.
        Add(new Unit("B", "Bytes", "data", () => 1.0, "KiB"), "bytes", "byte");
        Add(new Unit("kB", "Kilobytes", "data", () => 1e3, "KiB"));
        Add(new Unit("MB", "Megabytes", "data", () => 1e6, "MiB"));
        Add(new Unit("GB", "Gigabytes", "data", () => 1e9, "GiB"));
        Add(new Unit("KiB", "Kibibytes", "data", () => 1024.0, "kB"));
        Add(new Unit("MiB", "Mebibytes", "data", () => 1024.0 * 1024.0, "MB"));
        Add(new Unit("GiB", "Gibibytes", "data", () => 1024.0 * 1024.0 * 1024.0, "GB"));
    }

    private void Add(Unit unit, params string[] otherSpellings) {
        m_Units[unit.Symbol] = unit;
        foreach (var spelling in otherSpellings) m_Units[spelling] = unit;
    }

    public PaletteValue? TryEvaluate(string query) {
        query = query.Trim();
        if (query.Length == 0) return null;

        if (Timecode(query) is { } timecode) return timecode;

        var match = s_Target.Match(query);
        var left = match.Success ? match.Groups["left"].Value : query;
        var target = match.Success ? match.Groups["target"].Value : null;

        // A plain number first: "0xff" is 255, not 0x0f frames.
        if (Arithmetic.TryEvaluate(left, out var plain, out var parts)) return Plain(query, left, plain, parts, target);

        // Otherwise the longest unit the text ends with, after a number.
        for (var start = FirstUnitCharacter(left); start < left.Length; start++) {
            var spelling = left[start..];
            if (spelling == "%") return Arithmetic.TryEvaluate(left.AsSpan(0, start), out var percent, out _) && target is null ? Percent(query, percent) : null;
            if (spelling.Equals("db", StringComparison.OrdinalIgnoreCase)) {
                return Arithmetic.TryEvaluate(left.AsSpan(0, start), out var decibels, out _) && target is null or "linear" ? Decibels(query, decibels) : null;
            }

            if (!m_Units.TryGetValue(spelling, out var unit) || !Arithmetic.TryEvaluate(left.AsSpan(0, start), out var value, out _)) continue;

            return Convert(query, value, unit, target);
        }

        return null;
    }

    /// <summary>Where the text's trailing run of letters (a unit's spelling) begins.</summary>
    private static int FirstUnitCharacter(string text) {
        var start = text.Length;
        while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] is '%' or '°')) start--;
        return start;
    }

    // --- Units ---

    private PaletteValue? Convert(string query, double value, Unit from, string? target) {
        if (!m_Units.TryGetValue(target ?? from.DefaultTarget!, out var to) || to.Dimension != from.Dimension) return null;

        var answer = ConvertValue(value, from, to);
        if (answer is null) return null;

        // The same quantity in the dimension's other units, as copy rows.
        var forms = new List<(string, string)> { ("number", Format(answer.Value)) };
        foreach (var other in m_Units.Values.Distinct().Where(unit => unit.Dimension == from.Dimension && unit != from && unit != to).Take(4)) {
            if (ConvertValue(value, from, other) is { } converted) forms.Add((other.Name.ToLowerInvariant(), Show(converted, other)));
        }

        return new PaletteValue(Section, target is null ? Show(value, from) : query, target is null ? from.Name : "Expression", Show(answer.Value, to), to.Name) { Forms = forms };
    }

    private static double? ConvertValue(double value, Unit from, Unit to) {
        // A rate is the reciprocal of a duration: 16.667 ms is 60 fps.
        var milliseconds = from.Symbol == "fps" ? 1000.0 / value : value * from.Factor();
        var result = to.Symbol == "fps" ? 1000.0 / milliseconds : milliseconds / to.Factor();
        return double.IsNaN(result) || double.IsInfinity(result) ? null : result;
    }

    private static string Show(double value, Unit unit) => unit.Attached ? Format(value) + unit.Symbol : $"{Format(value)} {unit.Symbol}";

    // --- Plain numbers ---

    private static PaletteValue? Plain(string query, string expression, double value, Arithmetic.Parts parts, string? target) {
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
        if (parts == Arithmetic.Parts.None) return null;

        var forms = new List<(string, string)>();
        if (whole is { } integer && parts.HasFlag(Arithmetic.Parts.OtherBase)) {
            forms.Add(("hexadecimal", Hex(integer)));
            forms.Add(("binary", Binary(integer)));
        }

        return new PaletteValue(Section, expression, parts.HasFlag(Arithmetic.Parts.Operator) ? "Expression" : "Number", Format(value), parts.HasFlag(Arithmetic.Parts.Operator) ? "Result" : "Decimal") { Forms = forms };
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

    /// <summary>mm:ss, hh:mm:ss or hh:mm:ss:ff as seconds, with the frame count at the configured rate.</summary>
    private PaletteValue? Timecode(string query) {
        var match = s_Timecode.Match(query);
        if (!match.Success) return null;

        var fields = new[] { "a", "b", "c", "d" }.Where(name => match.Groups[name].Success).Select(name => double.Parse(match.Groups[name].Value, CultureInfo.InvariantCulture)).ToArray();
        var fps = m_FramesPerSecond();
        var seconds = fields.Length switch {
            2 => fields[0] * 60.0 + fields[1],
            3 => fields[0] * 3600.0 + fields[1] * 60.0 + fields[2],
            _ => fields[0] * 3600.0 + fields[1] * 60.0 + fields[2] + fields[3] / fps,
        };

        return new PaletteValue(Section, query, fields.Length == 4 ? "Timecode with frames" : "Timecode", $"{Format(seconds)} s", "Seconds") {
            Forms = [($"frames at {Format(fps)} fps", Format(Math.Round(seconds * fps))), ("milliseconds", $"{Format(seconds * 1000.0)} ms")],
        };
    }

    /// <summary>Up to six decimals, without trailing zeros or an exponent.</summary>
    internal static string Format(double value) {
        var text = Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }
}

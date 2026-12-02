using System;
using System.Collections.Generic;
using System.Linq;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// What a quantity measures, as a power of each base measure. Frames are a count of their own, so a frame rate is
/// frames per time and <c>10s * 60fps</c> comes out in frames (#681).
/// </summary>
internal readonly record struct Measure(int Length, int Time, int Angle, int Data, int Frames) {
    public static Measure OfLength => new(1, 0, 0, 0, 0);
    public static Measure OfTime => new(0, 1, 0, 0, 0);
    public static Measure OfAngle => new(0, 0, 1, 0, 0);
    public static Measure OfData => new(0, 0, 0, 1, 0);
    public static Measure OfFrames => new(0, 0, 0, 0, 1);
    public static Measure OfFrameRate => new(0, -1, 0, 0, 1);

    /// <summary>A plain number.</summary>
    public bool IsNone => this == default;

    public Measure Power(int exponent) => new(Length * exponent, Time * exponent, Angle * exponent, Data * exponent, Frames * exponent);

    public static Measure operator *(Measure a, Measure b) => new(a.Length + b.Length, a.Time + b.Time, a.Angle + b.Angle, a.Data + b.Data, a.Frames + b.Frames);
    public static Measure operator /(Measure a, Measure b) => a * b.Power(-1);
}

/// <summary>
/// A unit: how it is written, what it measures, and how many base units one of it is. The base units are pixels,
/// milliseconds, degrees, bytes and frames.
/// </summary>
/// <param name="DefaultTarget">The unit a lone value in this unit converts to when none is asked for.</param>
/// <param name="Attached">Whether the symbol is written right after the number ("16px") or after a space ("90 frames").</param>
internal sealed record QuantityUnit(string Symbol, string Name, Measure Measure, Func<double> Factor, string? DefaultTarget = null, bool Attached = false);

/// <summary>
/// A number and its unit, which can be a product of units and their powers ("MB/s"). The number is kept in base
/// units, so quantities in different units of one measure add up directly; <see cref="Value"/> is what to show.
/// </summary>
internal readonly struct Quantity {
    public Quantity(double baseValue, IReadOnlyList<(QuantityUnit Unit, int Exponent)> units, bool isPercent = false) {
        BaseValue = baseValue;
        Units = units;
        IsPercent = isPercent;
    }

    public double BaseValue { get; }

    /// <summary>The units it is shown in, each with its power. Empty for a plain number.</summary>
    public IReadOnlyList<(QuantityUnit Unit, int Exponent)> Units { get; }

    /// <summary>Written with a percent sign: a fraction, which added to a number means that share of the number.</summary>
    public bool IsPercent { get; }

    public Measure Measure => Units.Aggregate(default(Measure), (measure, term) => measure * term.Unit.Measure.Power(term.Exponent));

    /// <summary>The number in the quantity's own units.</summary>
    public double Value => Units.Aggregate(BaseValue, (value, term) => value / Math.Pow(term.Unit.Factor(), term.Exponent));

    /// <summary>Its one unit, when it has exactly one to the first power.</summary>
    public QuantityUnit? SingleUnit => Units.Count == 1 && Units[0].Exponent == 1 ? Units[0].Unit : null;

    /// <summary>The unit as written after the number: "px", "MB/s", "px²", or "" for a plain number.</summary>
    public string Symbol {
        get {
            var over = string.Join("·", Units.Where(term => term.Exponent > 0).Select(term => term.Unit.Symbol + Superscript(term.Exponent)));
            var under = string.Join("·", Units.Where(term => term.Exponent < 0).Select(term => term.Unit.Symbol + Superscript(-term.Exponent)));
            return under.Length == 0 ? over : $"{(over.Length == 0 ? "1" : over)}/{under}";
        }
    }

    private static string Superscript(int exponent) => exponent switch {
        1 => "",
        2 => "²",
        3 => "³",
        _ => "^" + exponent,
    };
}

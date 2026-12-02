using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// Answers Tailwind's named sizes in pixels and rem: font sizes (<c>text-lg</c>), container sizes (<c>xl</c>,
/// <c>max-w-2xl</c>) and the spacing scale (<c>p-4</c>, <c>gap-2.5</c>, a quarter rem per step).
/// </summary>
[NoAutoStaticsCleanup]
public sealed class TailwindProvider : IPaletteValueProvider {
    private const string Section = "Tailwind";

    private static readonly Dictionary<string, double> s_FontSizes = new(StringComparer.OrdinalIgnoreCase) {
        ["text-xs"] = 0.75, ["text-sm"] = 0.875, ["text-base"] = 1.0, ["text-lg"] = 1.125, ["text-xl"] = 1.25, ["text-2xl"] = 1.5, ["text-3xl"] = 1.875,
        ["text-4xl"] = 2.25, ["text-5xl"] = 3.0, ["text-6xl"] = 3.75, ["text-7xl"] = 4.5, ["text-8xl"] = 6.0, ["text-9xl"] = 8.0,
    };

    private static readonly Dictionary<string, double> s_ContainerSizes = new(StringComparer.OrdinalIgnoreCase) {
        ["3xs"] = 16.0, ["2xs"] = 18.0, ["xs"] = 20.0, ["sm"] = 24.0, ["md"] = 28.0, ["lg"] = 32.0, ["xl"] = 36.0, ["2xl"] = 42.0, ["3xl"] = 48.0,
        ["4xl"] = 56.0, ["5xl"] = 64.0, ["6xl"] = 72.0, ["7xl"] = 80.0,
    };

    private static readonly Regex s_Sized = new(@"^(?:min-|max-)?(?:w|h|size|basis)-(?<name>\d?x[sl]|sm|md|lg)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Spacing = new(
        @"^-?(?:p[xytrblse]?|m[xytrblse]?|gap(?:-[xy])?|space-[xy]|w|h|size|min-w|max-w|min-h|max-h|basis|inset(?:-[xy])?|top|right|bottom|left|start|end|translate-[xy]|scroll-[mp][xytrblse]?)-(?<steps>\d+(?:\.\d+)?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Func<double> m_PixelsPerRem;

    public TailwindProvider(Func<double> pixelsPerRem) {
        m_PixelsPerRem = pixelsPerRem;
    }

    public PaletteValue? TryEvaluate(string query) {
        query = query.Trim();

        if (s_FontSizes.TryGetValue(query, out var fontRem)) return Answer(query, "Font size", fontRem);
        if (s_ContainerSizes.TryGetValue(query, out var containerRem)) return Answer(query, "Container size", containerRem);

        var sized = s_Sized.Match(query);
        if (sized.Success && s_ContainerSizes.TryGetValue(sized.Groups["name"].Value, out containerRem)) return Answer(query, "Container size", containerRem);

        var spacing = s_Spacing.Match(query);
        if (spacing.Success && double.TryParse(spacing.Groups["steps"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var steps)) {
            return Answer(query, "Spacing", steps * 0.25);
        }

        return null;
    }

    private PaletteValue Answer(string query, string kind, double rem) =>
        new(Section, query, kind, QuantityProvider.Format(rem * m_PixelsPerRem()) + "px", "Pixels") {
            Forms = [("rem", QuantityProvider.Format(rem) + "rem"), ("number of pixels", QuantityProvider.Format(rem * m_PixelsPerRem()))],
        };
}

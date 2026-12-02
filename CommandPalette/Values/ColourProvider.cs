using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// Answers a colour: hex with 3, 4, 6 or 8 digits, <c>rgb()</c>, <c>rgba()</c>, <c>hsv()</c> or <c>hsl()</c>,
/// optionally followed by <c>to</c> and a form (<c>#abc to hsv</c>). Shows a swatch, and copies the colour as hex,
/// rgb, hsv, hsl, a <c>Color</c> or a <c>Color32</c>.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class ColourProvider : IPaletteValueProvider {
    private const string Section = "Colour";

    private static readonly Regex s_Target = new(@"^(?<left>.+?)\s+(?:to|in|as)\s+(?<target>\S+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Hex = new("^#(?<digits>[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex s_Function = new(
        @"^(?<name>rgba?|hsva?|hsla?)\(\s*(?<a>[\d.]+)(?:deg)?\s*,\s*(?<b>[\d.]+)%?\s*,\s*(?<c>[\d.]+)%?\s*(?:,\s*(?<d>[\d.]+)(?<dp>%?)\s*)?\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public PaletteValue? TryEvaluate(string query) {
        query = query.Trim();
        var match = s_Target.Match(query);
        var left = match.Success ? match.Groups["left"].Value.Trim() : query;
        var target = match.Success ? match.Groups["target"].Value.ToLowerInvariant() : null;

        if (Parse(left) is not { } colour) return null;

        var forms = Forms(colour);
        if (target is null) {
            // The colour itself is the answer: a swatch, with hex as what Enter copies.
            return new PaletteValue(Section, left, "Colour", forms[0].Text, "Detected colour") { Swatch = colour, Forms = forms.Skip(1).Select(form => (form.Name, form.Text)).ToList() };
        }

        var wanted = forms.FindIndex(form => form.Keys.Contains(target));
        if (wanted < 0) return null;

        return new PaletteValue(Section, query, "Expression", forms[wanted].Text, forms[wanted].Name) {
            Forms = forms.Where((_, index) => index != wanted).Select(form => (form.Name, form.Text)).ToList(),
        };
    }

    private static Color? Parse(string text) {
        var hex = s_Hex.Match(text);
        if (hex.Success) {
            var digits = hex.Groups["digits"].Value;
            if (digits.Length <= 4) digits = string.Concat(digits.Select(digit => $"{digit}{digit}"));

            var channels = Enumerable.Range(0, digits.Length / 2).Select(i => int.Parse(digits.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0f).ToArray();
            return new Color(channels[0], channels[1], channels[2], channels.Length == 4 ? channels[3] : 1.0f);
        }

        var function = s_Function.Match(text);
        if (!function.Success) return null;
        if (!Number(function, "a", out var a) || !Number(function, "b", out var b) || !Number(function, "c", out var c)) return null;

        // Alpha is 0 to 1, or a percentage.
        var alpha = 1.0f;
        if (function.Groups["d"].Success) {
            if (!Number(function, "d", out alpha)) return null;
            if (function.Groups["dp"].Value == "%") alpha /= 100.0f;
        }

        var name = function.Groups["name"].Value.ToLowerInvariant();
        Color colour;
        if (name.StartsWith("rgb", StringComparison.Ordinal)) {
            colour = new Color(a / 255.0f, b / 255.0f, c / 255.0f);
        } else if (name.StartsWith("hsv", StringComparison.Ordinal)) {
            colour = Color.HSVToRGB(Mathf.Repeat(a, 360.0f) / 360.0f, Mathf.Clamp01(b / 100.0f), Mathf.Clamp01(c / 100.0f));
        } else {
            // HSL to HSV.
            var lightness = Mathf.Clamp01(c / 100.0f);
            var value = lightness + Mathf.Clamp01(b / 100.0f) * Mathf.Min(lightness, 1.0f - lightness);
            var saturation = value <= 0.0f ? 0.0f : 2.0f * (1.0f - lightness / value);
            colour = Color.HSVToRGB(Mathf.Repeat(a, 360.0f) / 360.0f, saturation, value);
        }

        colour.a = Mathf.Clamp01(alpha);
        return new Color(Mathf.Clamp01(colour.r), Mathf.Clamp01(colour.g), Mathf.Clamp01(colour.b), colour.a);
    }

    private static bool Number(Match match, string group, out float value) =>
        float.TryParse(match.Groups[group].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    /// <summary>Every form the colour is offered in, hex first, each with the words that ask for it after "to".</summary>
    private static List<(string Name, string Text, string[] Keys)> Forms(Color colour) {
        Color32 bytes = colour;
        var opaque = bytes.a == 255;
        Color.RGBToHSV(colour, out var hue, out var saturation, out var value);

        // HSV to HSL.
        var lightness = value * (1.0f - saturation / 2.0f);
        var hslSaturation = lightness is <= 0.0f or >= 1.0f ? 0.0f : (value - lightness) / Mathf.Min(lightness, 1.0f - lightness);

        var alpha = F(colour.a, 3);
        var degrees = F(hue * 360.0f, 0);
        return [
            ("hex", opaque ? $"#{bytes.r:x2}{bytes.g:x2}{bytes.b:x2}" : $"#{bytes.r:x2}{bytes.g:x2}{bytes.b:x2}{bytes.a:x2}", ["hex"]),
            ("rgb", opaque ? $"rgb({bytes.r}, {bytes.g}, {bytes.b})" : $"rgba({bytes.r}, {bytes.g}, {bytes.b}, {alpha})", ["rgb", "rgba", "uss", "css"]),
            ("hsv", $"hsv({degrees}deg, {F(saturation * 100.0f, 1)}%, {F(value * 100.0f, 1)}%)", ["hsv"]),
            ("hsl", $"hsl({degrees}deg, {F(hslSaturation * 100.0f, 1)}%, {F(lightness * 100.0f, 1)}%)", ["hsl"]),
            ("Color", opaque
                ? $"new Color({F(colour.r, 3)}f, {F(colour.g, 3)}f, {F(colour.b, 3)}f)"
                : $"new Color({F(colour.r, 3)}f, {F(colour.g, 3)}f, {F(colour.b, 3)}f, {alpha}f)", ["color", "colour", "c#"]),
            ("Color32", $"new Color32({bytes.r}, {bytes.g}, {bytes.b}, {bytes.a})", ["color32", "colour32"]),
        ];

        static string F(float number, int decimals) => Math.Round(number, decimals).ToString("0.###", CultureInfo.InvariantCulture);
    }
}

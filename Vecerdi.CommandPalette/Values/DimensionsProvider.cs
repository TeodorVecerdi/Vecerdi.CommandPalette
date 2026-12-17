using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;

namespace Vecerdi.CommandPalette.Values;

/// <summary>
/// Answers a width and height: its aspect ratio (<c>1920x1080</c> is 16:9), or with a texture format after it
/// (<c>2048x2048 rgba32</c>) the memory a texture of that size takes.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class DimensionsProvider : IPaletteValueProvider {
    private static readonly Regex s_Dimensions = new(@"^(?<w>\d{1,6})\s*[x×]\s*(?<h>\d{1,6})(?:\s+(?<format>[\w ]+?))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Bits per pixel, by the name the format is asked for with (spaces and case ignored).</summary>
    private static readonly Dictionary<string, (string Name, double BitsPerPixel)> s_Formats = new(StringComparer.OrdinalIgnoreCase) {
        ["r8"] = ("R8", 8), ["alpha8"] = ("Alpha8", 8), ["a8"] = ("Alpha8", 8),
        ["rg16"] = ("RG16", 16), ["r16"] = ("R16", 16), ["rgb565"] = ("RGB565", 16),
        ["rgb24"] = ("RGB24", 24), ["rgb"] = ("RGB24", 24),
        ["rgba32"] = ("RGBA32", 32), ["rgba"] = ("RGBA32", 32), ["argb32"] = ("ARGB32", 32), ["bgra32"] = ("BGRA32", 32),
        ["rhalf"] = ("RHalf", 16), ["rgbahalf"] = ("RGBAHalf", 64), ["rfloat"] = ("RFloat", 32), ["rgbafloat"] = ("RGBAFloat", 128),
        ["dxt1"] = ("DXT1", 4), ["bc1"] = ("BC1", 4), ["bc4"] = ("BC4", 4),
        ["dxt5"] = ("DXT5", 8), ["bc3"] = ("BC3", 8), ["bc5"] = ("BC5", 8), ["bc6h"] = ("BC6H", 8), ["bc7"] = ("BC7", 8),
        ["etc2"] = ("ETC2 RGB", 4), ["etc2rgba"] = ("ETC2 RGBA8", 8),
        ["astc4x4"] = ("ASTC 4x4", 8), ["astc5x5"] = ("ASTC 5x5", 5.12), ["astc6x6"] = ("ASTC 6x6", 128.0 / 36.0), ["astc8x8"] = ("ASTC 8x8", 2),
    };

    public PaletteValue? TryEvaluate(string query) {
        var match = s_Dimensions.Match(query.Trim());
        if (!match.Success) return null;

        var width = long.Parse(match.Groups["w"].Value, CultureInfo.InvariantCulture);
        var height = long.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture);
        if (width == 0 || height == 0) return null;

        var size = $"{width}×{height}";
        if (!match.Groups["format"].Success) {
            var divisor = GreatestCommonDivisor(width, height);
            return new PaletteValue("Aspect ratio", size, "Size", $"{width / divisor}:{height / divisor}", "Aspect ratio") {
                Forms = [
                    ("width over height", QuantityProvider.Format((double)width / height)),
                    ("megapixels", QuantityProvider.Format(width * height / 1e6) + " MP"),
                ],
            };
        }

        if (!s_Formats.TryGetValue(match.Groups["format"].Value.Replace(" ", ""), out var format)) return null;

        var bytes = width * height * format.BitsPerPixel / 8.0;
        return new PaletteValue("Texture memory", $"{size} {format.Name}", "Texture", Size(bytes), "Without mipmaps") {
            // A full mip chain adds a third.
            Forms = [("with mipmaps", Size(bytes * 4.0 / 3.0)), ("bytes", QuantityProvider.Format(bytes))],
        };
    }

    private static string Size(double bytes) => bytes switch {
        >= 1024.0 * 1024.0 * 1024.0 => QuantityProvider.Format(Math.Round(bytes / (1024.0 * 1024.0 * 1024.0), 2)) + " GiB",
        >= 1024.0 * 1024.0 => QuantityProvider.Format(Math.Round(bytes / (1024.0 * 1024.0), 2)) + " MiB",
        >= 1024.0 => QuantityProvider.Format(Math.Round(bytes / 1024.0, 2)) + " KiB",
        _ => QuantityProvider.Format(bytes) + " B",
    };

    private static long GreatestCommonDivisor(long a, long b) {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}

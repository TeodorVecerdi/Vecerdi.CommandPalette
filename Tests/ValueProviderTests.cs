using System.Linq;
using NUnit.Framework;
using Vecerdi.CommandPalette.Values;

namespace Vecerdi.CommandPalette.Tests;

[TestFixture]
public sealed class ValueProviderTests {
    private readonly IPaletteValueProvider[] m_Providers = [
        new ColourProvider(),
        new TailwindProvider(() => 16.0),
        new DimensionsProvider(),
        new QuantityProvider(() => 16.0, () => 60.0),
    ];

    private PaletteValue? Evaluate(string query) => m_Providers.Select(provider => provider.TryEvaluate(query)).FirstOrDefault(value => value is not null);

    /// <summary>The answer, then the other forms: "1rem | number=1".</summary>
    private string? Answer(string query) =>
        Evaluate(query) is { } value ? string.Join(" | ", new[] { value.Answer }.Concat(value.Forms.Select(form => $"{form.Name}={form.Text}"))) : null;

    // --- Arithmetic ---

    [TestCase("2*(3+4.5)", 15.0)]
    [TestCase("1920/16", 120.0)]
    [TestCase("-(2 + 3) * 2", -10.0)]
    [TestCase("0xFF + 1", 256.0)]
    [TestCase("0b1010", 10.0)]
    [TestCase(".5 * 4", 2.0)]
    public void Arithmetic_Evaluates(string text, double expected) {
        Assert.That(Arithmetic.TryEvaluate(text, out var value, out _), Is.True);
        Assert.That(value, Is.EqualTo(expected).Within(1e-9));
    }

    [TestCase("")]
    [TestCase("2 +")]
    [TestCase("(2")]
    [TestCase("2 3")]
    [TestCase("abc")]
    [TestCase("1/0")]
    [TestCase("1..2")]
    public void Arithmetic_RefusesWhatItCantWorkOut(string text) {
        Assert.That(Arithmetic.TryEvaluate(text, out _, out _), Is.False);
    }

    [Test]
    public void Arithmetic_SurvivesDeepNesting() {
        Assert.That(Arithmetic.TryEvaluate(new string('(', 5000) + "1", out _, out _), Is.False);
    }

    // --- Quantities ---

    [TestCase("16px", "1rem")]
    [TestCase("1.5rem", "24px")]
    [TestCase("1920/16 px to rem", "7.5rem")]
    [TestCase("4tw", "16px")]
    [TestCase("90 frames in ms", "1500 ms")]
    [TestCase("16.667ms", "59.9988 fps")]
    [TestCase("60fps", "16.666667 ms")]
    [TestCase("90deg", "1.570796 rad")]
    [TestCase("0.5 turn", "180 deg")]
    [TestCase("(1024*3) mb in gib", "2.861023 GiB")]
    [TestCase("2 min", "120 s")]
    public void Quantities_Convert(string query, string expected) {
        Assert.That(Evaluate(query)!.Answer, Is.EqualTo(expected));
    }

    [Test]
    public void AQuantity_OffersItsOtherUnits() {
        Assert.That(Answer("16px"), Is.EqualTo("1rem | number=1 | tailwind spacing=4tw"));
        Assert.That(Evaluate("16px")!.InputLabel, Is.EqualTo("Pixels"));
        Assert.That(Evaluate("16px to rem")!.InputLabel, Is.EqualTo("Expression"));
    }

    [TestCase("16px to ms")]
    [TestCase("16px to parsecs")]
    [TestCase("px")]
    [TestCase("12")]
    [TestCase("reload scene")]
    [TestCase("os")]
    [TestCase("f")]
    public void NotAQuantity(string query) {
        Assert.That(Evaluate(query), Is.Null);
    }

    [TestCase("2*(3+4.5)", "15")]
    [TestCase("0xFF", "255 | hexadecimal=0xFF | binary=0b11111111")]
    [TestCase("255 to hex", "0xFF | decimal=255 | binary=0b11111111")]
    [TestCase("5 to bin", "0b101 | decimal=5 | hexadecimal=0x5")]
    [TestCase("80%", "0.8 | 0 to 255=204")]
    [TestCase("0.8 to %", "80%")]
    [TestCase("-6db", "0.501187")]
    [TestCase("0.5 to db", "-6.0206 dB")]
    [TestCase("01:30", "90 s | frames at 60 fps=5400 | milliseconds=90000 ms")]
    [TestCase("00:00:01:30", "1.5 s | frames at 60 fps=90 | milliseconds=1500 ms")]
    public void NumbersInOtherForms(string query, string expected) {
        Assert.That(Answer(query), Is.EqualTo(expected));
    }

    // --- Colours ---

    [TestCase("#abc", "#aabbcc")]
    [TestCase("#4C8FD6", "#4c8fd6")]
    [TestCase("#4c8fd680", "#4c8fd680")]
    [TestCase("rgb(76, 143, 214)", "#4c8fd6")]
    [TestCase("rgba(76, 143, 214, 0.5)", "#4c8fd680")]
    [TestCase("hsv(0, 100%, 100%)", "#ff0000")]
    [TestCase("hsl(120, 100%, 50%)", "#00ff00")]
    public void Colours_AreReadInEveryForm(string query, string expectedHex) {
        var value = Evaluate(query)!;
        Assert.That(value.Answer, Is.EqualTo(expectedHex));
        Assert.That(value.Swatch, Is.Not.Null);
    }

    [Test]
    public void AColour_IsOfferedInEveryForm() {
        Assert.That(Answer("#4c8fd6"), Is.EqualTo(
            "#4c8fd6 | rgb=rgb(76, 143, 214) | hsv=hsv(211deg, 64.5%, 83.9%) | hsl=hsl(211deg, 62.7%, 56.9%) | " +
            "Color=new Color(0.298f, 0.561f, 0.839f) | Color32=new Color32(76, 143, 214, 255)"));
    }

    [TestCase("#abc to hsv", "hsv(210deg, 16.7%, 80%)")]
    [TestCase("#abc to color", "new Color(0.667f, 0.733f, 0.8f)")]
    [TestCase("#abc as color32", "new Color32(170, 187, 204, 255)")]
    [TestCase("rgb(255, 0, 0) to hex", "#ff0000")]
    public void AColour_ConvertsToANamedForm(string query, string expected) {
        var value = Evaluate(query)!;
        Assert.That(value.Answer, Is.EqualTo(expected));
        Assert.That(value.Swatch, Is.Null);
    }

    [TestCase("#abcde")]
    [TestCase("#xyz")]
    [TestCase("#abc to parsecs")]
    public void NotAColour(string query) {
        Assert.That(Evaluate(query), Is.Null);
    }

    // --- Tailwind ---

    [TestCase("text-lg", "18px | rem=1.125rem | number of pixels=18")]
    [TestCase("xl", "576px | rem=36rem | number of pixels=576")]
    [TestCase("max-w-2xl", "672px | rem=42rem | number of pixels=672")]
    [TestCase("p-4", "16px | rem=1rem | number of pixels=16")]
    [TestCase("gap-2.5", "10px | rem=0.625rem | number of pixels=10")]
    [TestCase("-mt-2", "8px | rem=0.5rem | number of pixels=8")]
    public void TailwindNames_BecomePixels(string query, string expected) {
        Assert.That(Answer(query), Is.EqualTo(expected));
    }

    // --- Sizes ---

    [TestCase("1920x1080", "16:9 | width over height=1.777778 | megapixels=2.0736 MP")]
    [TestCase("2048 x 2048 rgba32", "16 MiB | with mipmaps=21.33 MiB | bytes=16777216")]
    [TestCase("1024x1024 bc7", "1 MiB | with mipmaps=1.33 MiB | bytes=1048576")]
    [TestCase("4096x4096 astc 6x6", "7.11 MiB | with mipmaps=9.48 MiB | bytes=7456540.444444")]
    public void Sizes_GiveARatioOrTextureMemory(string query, string expected) {
        Assert.That(Answer(query), Is.EqualTo(expected));
    }

    [Test]
    public void AProduct_IsArithmetic_NotASize() {
        Assert.That(Evaluate("1920*1080")!.Answer, Is.EqualTo("2073600"));
    }
}

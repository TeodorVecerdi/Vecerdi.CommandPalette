using System.Linq;
using NUnit.Framework;

namespace Vecerdi.CommandPalette.Tests;

[TestFixture]
public sealed class PaletteMatcherTests {
    private static int? Score(string query, string text) =>
        PaletteMatcher.TryMatch(PaletteMatcher.Normalize(query), text, out var score) ? score : null;

    /// <summary>The text with the matched letters in brackets, such as "[R]eload [S]cene".</summary>
    private static string? Marked(string query, string text) {
        var normalized = PaletteMatcher.Normalize(query);
        var positions = new int[normalized.Length];
        if (!PaletteMatcher.TryMatch(normalized, text, out _, positions)) return null;

        return string.Concat(text.Select((c, i) => positions.Contains(i) ? $"[{c}]" : c.ToString()));
    }

    [TestCase("rs", "Reload Scene", "[R]eload [S]cene")]
    [TestCase("os", "Open Scene", "[O]pen [S]cene")]
    [TestCase("cons", "Console", "[C][o][n][s]ole")]
    [TestCase("theme", "Theme Editor", "[T][h][e][m][e] Editor")]
    [TestCase("navman", "NavigationManager", "[N][a][v]igation[M][a][n]ager")]
    [TestCase("navmgr", "NavigationManager", "[N][a][v]igation[M]ana[g]e[r]")]
    [TestCase("reimp", "Assets › Reimport All", "Assets › [R][e][i][m][p]ort All")]
    [TestCase("c32", "new Color32", "new [C]olor[3][2]")]
    [TestCase("R S", "Reload Scene", "[R]eload [S]cene")]
    public void Matches_AtWordStartsAndRuns(string query, string text, string expected) {
        Assert.That(Marked(query, text), Is.EqualTo(expected));
    }

    // Short queries don't match letters scattered inside words: "rs" used to light up everything with an r and an s.
    [TestCase("rs", "Clear Selection")]
    [TestCase("rs", "Project Settings › Player")]
    [TestCase("os", "Console")]
    [TestCase("xyz", "Reload Scene")]
    [TestCase("sr", "Reload Scene")]
    [TestCase("reload scenes", "Reload Scene")]
    public void DoesNotMatch(string query, string text) {
        Assert.That(Score(query, text), Is.Null);
    }

    [Test]
    public void EmptyQuery_MatchesEverythingAtZero() {
        Assert.That(Score("", "Anything"), Is.EqualTo(0));
        Assert.That(Score("   ", "Anything"), Is.EqualTo(0));
    }

    [Test]
    public void FromFourLetters_AStrayLetterIsAllowed_AtALowScore() {
        Assert.That(Score("sole", "Console"), Is.Not.Null);
        Assert.That(Score("ole", "Console"), Is.Null);
        Assert.That(Score("sole", "Console"), Is.LessThan(Score("cons", "Console")));
    }

    [Test]
    public void APrefix_BeatsTheSameLettersLaterOn() {
        Assert.That(Score("prof", "Profiler"), Is.GreaterThan(Score("prof", "Scope Profiler")));
    }

    [Test]
    public void OfTwoPrefixes_TheShorterTextWins_AndTheWholeTextMost() {
        Assert.That(Score("cons", "Console"), Is.GreaterThan(Score("cons", "Constant Force")));
        Assert.That(Score("player", "Player"), Is.GreaterThan(Score("player", "PlayerStubPostprocessor")));
    }

    [Test]
    public void ARun_BeatsInitials_ForTheSameQuery() {
        // "play": the word itself is a better match than P-L-A-Y spread over four words.
        Assert.That(Score("play", "Enter Play Mode"), Is.GreaterThan(Score("play", "Paste Linked Area Yonder")));
    }

    [Test]
    public void LongTexts_AndLongQueries_Match() {
        var text = string.Join(" ", Enumerable.Repeat("Assets/Scripts/Some.Long.Namespace/Folder", 20)) + "/NavigationManager.cs";
        Assert.That(Score("navigationmanager", text), Is.Not.Null);
    }
}

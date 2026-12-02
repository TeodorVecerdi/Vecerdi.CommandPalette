using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Vecerdi.CommandPalette.Tests;

[TestFixture]
public sealed class PaletteSearchTests {
    private sealed class ListProvider : IPaletteListProvider {
        public string Section { get; init; } = "";
        public int Weight { get; init; }
        public bool ShowWhenEmpty { get; init; }
        public List<PaletteItem> Items { get; } = [];
        public IReadOnlyList<PaletteItem> GetItems() => Items;
    }

    private sealed class FixedValue : IPaletteValueProvider {
        public PaletteValue? TryEvaluate(string query) => query == "16px"
            ? new PaletteValue("Calculator", "16px", "Pixels", "1rem", "Rem") { Forms = [("number", "1")] }
            : null;
    }

    private readonly PaletteRecency m_Recency = new();
    private PaletteSearch m_Search = null!;

    private static PaletteItem Command(string title, string? shortName = null, PalettePage? page = null) =>
        new("command:" + title, title) { ShortName = shortName, Page = page };

    [SetUp]
    public void SetUp() {
        m_Recency.Load([]);

        var scenes = new PalettePage("Open Scene", () => new[] { "main", "Playground", "PlayerSandbox", "UITestBed" }
            .Select(name => new PaletteItem("scene:" + name, name)).ToList());

        var commands = new ListProvider { Section = "Commands", Weight = 300, ShowWhenEmpty = true };
        commands.Items.AddRange([
            Command("Open Scene", "OS", scenes),
            Command("Reload Scene", "RS"),
            Command("Recompile Code", "RC"),
            Command("Clear Selection", "CS"),
            Command("Enter Play Mode"),
            Command("Clear Console Entries", "CLR"),
        ]);

        var windows = new ListProvider { Section = "Windows", Weight = 200 };
        windows.Items.AddRange(new[] { "Console", "Profiler", "Scope Profiler", "Theme Editor" }.Select(name => new PaletteItem("window:" + name, name)));

        var assets = new ListProvider { Section = "Assets" };
        assets.Items.AddRange(new[] { "Playground", "ThemeWindow", "main" }.Select(name => new PaletteItem("asset:" + name, name)));

        m_Search = new PaletteSearch([commands, windows, assets], [new FixedValue()], m_Recency);
    }

    /// <summary>The results as "Section: a, b | Section: c".</summary>
    private string Results(string query, PalettePage? page = null) =>
        string.Join(" | ", m_Search.Search(query, page).Select(section =>
            $"{section.Title}: {(section.Value is { } value ? $"<{value.Answer}> " : "")}{string.Join(", ", section.Entries.Select(entry => entry.Item.Title))}".TrimEnd()));

    // --- The empty query ---

    [Test]
    public void EmptyQuery_BeforeAnythingWasUsed_ListsCommandsInTheirOrder() {
        Assert.That(Results(""), Is.EqualTo("Commands: Open Scene, Reload Scene, Recompile Code, Clear Selection, Enter Play Mode, Clear Console Entries"));
    }

    [Test]
    public void EmptyQuery_ListsRecentItemsFirst_FromAnyProvider() {
        m_Recency.Touch("command:Recompile Code");
        m_Recency.Touch("window:Console");

        Assert.That(Results(""), Is.EqualTo("Recent: Console, Recompile Code | Commands: Open Scene, Reload Scene, Clear Selection, Enter Play Mode, Clear Console Entries"));
    }

    [Test]
    public void EmptyQuery_SkipsRecentPageValues_AndItemsThatNoLongerExist() {
        m_Recency.Touch("scene:main");
        m_Recency.Touch("command:Deleted Since");

        Assert.That(Results(""), Does.StartWith("Commands: Open Scene"));
    }

    // --- Searching ---

    [TestCase("rs", "Commands: Reload Scene")]
    [TestCase("os", "Commands: Open Scene")]
    [TestCase("rc", "Commands: Recompile Code")]
    [TestCase("clr", "Commands: Clear Console Entries")]
    public void AShortName_FindsItsCommand_AndNothingElse(string query, string expected) {
        Assert.That(Results(query), Is.EqualTo(expected));
    }

    [Test]
    public void Sections_AreOrderedByTheirBestMatch() {
        // "Console" is a prefix match in Windows; in Commands the word comes second.
        Assert.That(Results("cons"), Is.EqualTo("Windows: Console | Commands: Clear Console Entries"));
    }

    [Test]
    public void ABetterMatch_OutranksAHeavierProvider() {
        Assert.That(Results("play"), Does.StartWith("Assets: Playground | Commands: Enter Play Mode"));
    }

    [Test]
    public void RecentUse_LiftsAnItem_AmongEqualMatches() {
        Assert.That(Results("prof"), Is.EqualTo("Windows: Profiler, Scope Profiler"));

        // "c": every command starting with C matches equally; the one used last comes first.
        Assert.That(Results("c"), Does.StartWith("Commands: Clear Selection, Clear Console Entries"));
        m_Recency.Touch("command:Clear Console Entries");
        Assert.That(Results("c"), Does.StartWith("Commands: Clear Console Entries, Clear Selection"));
    }

    [Test]
    public void AMatchFarWeakerThanTheBest_IsLeftOut() {
        var names = new ListProvider { Section = "Assets" };
        names.Items.AddRange(new[] { "NavigationManager", "BoringAvatarAssetManager", "Native Debug Mode Compilation" }.Select(name => new PaletteItem("asset:" + name, name)));
        var search = new PaletteSearch([names], [], m_Recency);

        // The third name has the letters of "navman" in order, but mostly one at a time inside its words.
        Assert.That(search.Search("navman").Single().Entries.Select(entry => entry.Item.Title).ToArray(), Is.EqualTo(new[] { "NavigationManager", "BoringAvatarAssetManager" }));
    }

    [Test]
    public void ASection_ShowsAtMostSixResults() {
        var many = new ListProvider { Section = "Assets" };
        many.Items.AddRange(Enumerable.Range(0, 20).Select(i => new PaletteItem("asset:" + i, "Texture " + i)));
        var search = new PaletteSearch([many], [], m_Recency);

        Assert.That(search.Search("tex").Single().Entries, Has.Count.EqualTo(PaletteSearch.MaxPerSection));
    }

    [Test]
    public void Entries_CarryTheMatchedPositions() {
        var entry = m_Search.Search("rs").Single().Entries.Single();
        Assert.That(entry.MatchedPositions, Is.EqualTo(new[] { 0, 7 }));
    }

    // --- Pages ---

    [Test]
    public void APage_ListsItsValues_RecentFirst() {
        var page = m_Search.Search("os").Single().Entries.Single().Item.Page!;
        Assert.That(Results("", page), Is.EqualTo("Open Scene: main, Playground, PlayerSandbox, UITestBed"));

        m_Recency.Touch("scene:UITestBed");
        Assert.That(Results("", page), Is.EqualTo("Open Scene: UITestBed, main, Playground, PlayerSandbox"));
        Assert.That(Results("pl", page), Is.EqualTo("Open Scene: Playground, PlayerSandbox"));
    }

    [TestCase("os pl", "Open Scene: Playground, PlayerSandbox")]
    [TestCase("OS pl", "Open Scene: Playground, PlayerSandbox")]
    [TestCase("os ", "Open Scene: main, Playground, PlayerSandbox, UITestBed")]
    [TestCase("os zzz", "Open Scene:")]
    public void ShortNameThenSpace_SearchesInsideThatCommand(string query, string expected) {
        Assert.That(Results(query), Is.EqualTo(expected));
    }

    [Test]
    public void ShortNameThenSpace_OnlyAppliesToCommandsWithAPage() {
        // RS has no page, so "rs x" is an ordinary query (which matches nothing here).
        Assert.That(Results("rs x"), Is.Empty);
    }

    // --- Values ---

    [Test]
    public void AValue_ComesFirst_WithItsOtherFormsAsCopyRows() {
        var sections = m_Search.Search("16px");

        Assert.That(sections[0].Title, Is.EqualTo("Calculator"));
        Assert.That(sections[0].Value!.Answer, Is.EqualTo("1rem"));

        var copy = sections[0].Entries.Single().Item;
        Assert.That(copy.Title, Is.EqualTo("1"));
        Assert.That(copy.Actions[0].CopyText, Is.EqualTo("1"));
    }
}

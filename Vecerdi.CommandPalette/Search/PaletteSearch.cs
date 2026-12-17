using System;
using System.Collections.Generic;
using System.Linq;

namespace Vecerdi.CommandPalette;

/// <summary>A group of results under one header. A value's section starts with its card.</summary>
public sealed class PaletteSection {
    public PaletteSection(string title, IReadOnlyList<PaletteEntry> entries, PaletteValue? value = null) {
        Title = title;
        Entries = entries;
        Value = value;
    }

    public string Title { get; }
    public IReadOnlyList<PaletteEntry> Entries { get; }

    /// <summary>The answered value this section shows as a card above its entries, if it is a value's section.</summary>
    public PaletteValue? Value { get; }
}

/// <summary>An item in the results, with where the query matched its title.</summary>
public sealed class PaletteEntry {
    public PaletteEntry(PaletteItem item, int score, int[] matchedPositions, int matchScore = 0) {
        Item = item;
        Score = score;
        MatchedPositions = matchedPositions;
        MatchScore = matchScore;
    }

    public PaletteItem Item { get; }

    /// <summary>What the results are ordered by: the match, the provider's weight and recent use together.</summary>
    public int Score { get; }

    /// <summary>How well the query matched the title alone, on the matcher's scale.</summary>
    public int MatchScore { get; }

    /// <summary>Indices into the item's title of the letters the query matched, for highlighting. Empty when nothing was typed.</summary>
    public int[] MatchedPositions { get; }
}

/// <summary>
/// Turns a query into the sections the palette shows (#680). No UI: the window renders what this returns, and tests
/// drive it directly.
/// </summary>
public sealed class PaletteSearch {
    /// <summary>How many results one section shows while searching the main list.</summary>
    public const int MaxPerSection = 6;

    /// <summary>How many recent items the empty query lists first.</summary>
    public const int MaxRecent = 5;

    /// <summary>An exact short name outranks any match.</summary>
    private const int ShortNameScore = 1_000_000;

    // A match's own score counts four times a provider's weight or the recency bonus, so those two order results of
    // similar quality and never lift a poor match over a good one.
    private const int MatchScoreFactor = 4;
    private const int MostRecentBonus = 120;
    private const int RecencyBonusStep = 20;

    // A match less than two thirds as good as the best one found is noise next to it: letters scattered through a
    // long name, when something else matches the query as words.
    private static bool IsWeak(PaletteEntry entry, int bestMatch) => entry.MatchScore * 3 < bestMatch * 2;

    private readonly IReadOnlyList<IPaletteListProvider> m_ListProviders;
    private readonly IReadOnlyList<IPaletteValueProvider> m_ValueProviders;
    private readonly PaletteRecency m_Recency;

    public PaletteSearch(IReadOnlyList<IPaletteListProvider> listProviders, IReadOnlyList<IPaletteValueProvider> valueProviders, PaletteRecency recency) {
        m_ListProviders = listProviders;
        m_ValueProviders = valueProviders;
        m_Recency = recency;
    }

    /// <summary>The results for <paramref name="query"/> in the main list, or inside <paramref name="page"/> when one is open.</summary>
    public IReadOnlyList<PaletteSection> Search(string query, PalettePage? page = null) {
        if (page is not null) {
            return [new PaletteSection(page.Title, SearchPage(query, page))];
        }

        // "os pl": a short name, a space, then text searches inside that item's page.
        if (FindPageOwner(query, out var rest) is { } owner) {
            return [new PaletteSection(owner.Title, SearchPage(rest, owner.Page!))];
        }

        var sections = new List<PaletteSection>();
        foreach (var provider in m_ValueProviders) {
            if (provider.TryEvaluate(query) is not { } value) continue;

            sections.Add(new PaletteSection(value.Section, value.Forms.Select(form => CopyEntry(value, form)).ToList(), value));
            break;
        }

        var normalized = PaletteMatcher.Normalize(query);
        if (normalized.Length == 0) {
            AddEmptyQuerySections(sections);
            return sections;
        }

        var perProvider = m_ListProviders.Select(provider => (provider, entries: Rank(normalized, provider.GetItems(), provider.Weight))).ToList();
        var bestMatch = perProvider.SelectMany(ranking => ranking.entries).Select(entry => entry.MatchScore).DefaultIfEmpty(0).Max();

        var ranked = new List<(PaletteSection Section, int Best)>();
        foreach (var (provider, all) in perProvider) {
            var entries = all.Where(entry => !IsWeak(entry, bestMatch)).Take(MaxPerSection).ToList();
            if (entries.Count == 0) continue;

            ranked.Add((new PaletteSection(provider.Section, entries), entries[0].Score));
        }

        // A stable sort: providers with equal best scores stay in registration order.
        sections.AddRange(ranked.OrderByDescending(section => section.Best).Select(section => section.Section));
        return sections;
    }

    /// <summary>The item whose page a query of the form "short name, space, text" searches, with that text.</summary>
    private PaletteItem? FindPageOwner(string query, out string rest) {
        rest = "";
        var trimmed = query.TrimStart();
        var space = trimmed.IndexOf(' ');
        if (space <= 0) return null;

        var shortName = trimmed.AsSpan(0, space);
        foreach (var provider in m_ListProviders) {
            foreach (var item in provider.GetItems()) {
                if (item.Page is null || item.ShortName is null || !shortName.Equals(item.ShortName, StringComparison.OrdinalIgnoreCase)) continue;

                rest = trimmed[(space + 1)..];
                return item;
            }
        }

        return null;
    }

    private IReadOnlyList<PaletteEntry> SearchPage(string query, PalettePage page) {
        var items = page.GetItems();
        var normalized = PaletteMatcher.Normalize(query);
        if (normalized.Length > 0) {
            var ranked = Rank(normalized, items, weight: 0);
            var bestMatch = ranked.Select(entry => entry.MatchScore).DefaultIfEmpty(0).Max();
            return ranked.Where(entry => !IsWeak(entry, bestMatch)).ToList();
        }

        // Nothing typed: the values used most recently first, the rest in the page's own order.
        return items
            .Select((item, index) => (item, index, rank: m_Recency.RankOf(item.Id)))
            .OrderBy(x => x.rank < 0 ? int.MaxValue : x.rank)
            .ThenBy(x => x.index)
            .Select(x => new PaletteEntry(x.item, 0, []))
            .ToList();
    }

    private void AddEmptyQuerySections(List<PaletteSection> sections) {
        var lists = m_ListProviders.Select(provider => (provider, items: provider.GetItems())).ToList();

        var recent = new List<PaletteEntry>();
        foreach (var id in m_Recency.Ids) {
            if (recent.Count == MaxRecent) break;

            // Ids of page values (a scene, a window) aren't in any main list and are skipped here.
            if (lists.SelectMany(list => list.items).FirstOrDefault(item => item.Id == id) is { } item) {
                recent.Add(new PaletteEntry(item, 0, []));
            }
        }

        if (recent.Count > 0) sections.Add(new PaletteSection("Recent", recent));

        foreach (var (provider, items) in lists) {
            if (!provider.ShowWhenEmpty) continue;

            var rest = items.Where(item => recent.All(entry => entry.Item != item)).Select(item => new PaletteEntry(item, 0, [])).ToList();
            if (rest.Count > 0) sections.Add(new PaletteSection(provider.Section, rest));
        }
    }

    private List<PaletteEntry> Rank(string normalizedQuery, IReadOnlyList<PaletteItem> items, int weight) {
        var entries = new List<PaletteEntry>();
        Span<int> positions = normalizedQuery.Length <= 64 ? stackalloc int[normalizedQuery.Length] : new int[normalizedQuery.Length];

        foreach (var item in items) {
            var matched = PaletteMatcher.TryMatch(normalizedQuery, item.Title, out var matchScore, positions);
            var isShortName = item.ShortName is { } shortName && shortName.Equals(normalizedQuery, StringComparison.OrdinalIgnoreCase);
            if (!matched && !isShortName) continue;

            var recencyRank = m_Recency.RankOf(item.Id);
            var recencyBonus = recencyRank < 0 ? 0 : Math.Max(0, MostRecentBonus - RecencyBonusStep * recencyRank);
            var score = isShortName ? ShortNameScore + recencyBonus : matchScore * MatchScoreFactor + weight + recencyBonus;

            // A short name that isn't also the title's initials still counts as a full match of that many letters.
            if (!matched) matchScore = PaletteMatcher.WordStartScore * normalizedQuery.Length;
            entries.Add(new PaletteEntry(item, score, matched ? positions.ToArray() : [], matchScore));
        }

        // Stable, so equal scores keep the provider's order.
        return entries.OrderByDescending(entry => entry.Score).ToList();
    }

    private static PaletteEntry CopyEntry(PaletteValue value, (string Name, string Text) form) {
        var item = new PaletteItem($"value:{value.Section}:{form.Name}", form.Text) {
            Subtitle = $"Copy as {form.Name}",
            Icon = PaletteIcon.Editor("Clipboard"),
            Actions = [PaletteAction.Copy("Copy", form.Text)],
        };
        return new PaletteEntry(item, 0, []);
    }
}

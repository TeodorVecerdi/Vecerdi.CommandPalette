using System.Collections.Generic;
using UnityEngine;

namespace Vecerdi.CommandPalette;

/// <summary>
/// A source of items the palette matches and ranks itself: commands, windows, menu entries, assets. Every list
/// provider goes through the same matcher, so their results compare on one scale.
/// </summary>
public interface IPaletteListProvider {
    /// <summary>The header its results appear under.</summary>
    string Section { get; }

    /// <summary>
    /// Added to the score of each of its matches, on the matcher's scale (a word start is worth
    /// <see cref="PaletteMatcher.WordStartScore"/>). Breaks ties between providers; it doesn't override a clearly
    /// better match.
    /// </summary>
    int Weight { get; }

    /// <summary>Whether its items are listed, in their own order, when nothing has been typed.</summary>
    bool ShowWhenEmpty { get; }

    /// <summary>The items available right now. Called per query: cache inside the provider if building the list is slow.</summary>
    IReadOnlyList<PaletteItem> GetItems();
}

/// <summary>A list provider whose items can change while the editor runs, told when the palette opens.</summary>
public interface IPaletteRefreshable {
    void Refresh();
}

/// <summary>
/// Reads the query as a value (a colour, a quantity with a unit, arithmetic) and answers it. Not ranked against list
/// items: an answer is shown first, as a card.
/// </summary>
public interface IPaletteValueProvider {
    /// <summary>The answer to <paramref name="query"/>, or null when it isn't something this provider reads.</summary>
    PaletteValue? TryEvaluate(string query);
}

/// <summary>An answered value: what was read on one side, the answer on the other, and the other forms it can be copied in.</summary>
public sealed class PaletteValue {
    public PaletteValue(string section, string input, string inputLabel, string answer, string answerLabel) {
        Section = section;
        Input = input;
        InputLabel = inputLabel;
        Answer = answer;
        AnswerLabel = answerLabel;
    }

    /// <summary>The header the card appears under, such as Calculator or Colour.</summary>
    public string Section { get; }

    public string Input { get; }
    public string InputLabel { get; }

    /// <summary>What Enter copies.</summary>
    public string Answer { get; }

    public string AnswerLabel { get; }

    /// <summary>Set when the value is a colour, to show a swatch.</summary>
    public Color? Swatch { get; init; }

    /// <summary>Other forms of the answer, each copied by its own row under the card: a name and the text.</summary>
    public IReadOnlyList<(string Name, string Text)> Forms { get; init; } = [];
}

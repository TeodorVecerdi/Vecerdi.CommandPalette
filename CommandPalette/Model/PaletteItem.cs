using System;
using System.Collections.Generic;
using Vecerdi.CommandPalette.Core;

namespace Vecerdi.CommandPalette;

/// <summary>
/// One thing the palette can list: a command, a window, a menu entry, an asset, a value to copy. It either does
/// something (<see cref="Actions"/>, the first being what Enter runs) or asks for a value from a second list
/// (<see cref="Page"/>). Nothing here knows about the window, so the same items can feed other front ends (#680).
/// </summary>
public sealed class PaletteItem {
    /// <param name="id">Stable across sessions and unique across providers, such as <c>command:Type.Method</c>; recency is kept by it.</param>
    public PaletteItem(string id, string title) {
        Id = id;
        Title = title;
    }

    public string Id { get; }
    public string Title { get; }

    /// <summary>Shown dimmed after the title: a description, or an asset's path.</summary>
    public string? Subtitle { get; init; }

    /// <summary>A few letters that select this item outright when typed exactly, such as <c>OS</c> for Open Scene.</summary>
    public string? ShortName { get; init; }

    public IconResource Icon { get; init; }

    /// <summary>What the item can do, the default first. Empty when the item opens a <see cref="Page"/>.</summary>
    public IReadOnlyList<PaletteAction> Actions { get; init; } = [];

    /// <summary>The list this item's value is picked from, for an item that needs one before it can run.</summary>
    public PalettePage? Page { get; init; }
}

/// <summary>Something an item can do. <see cref="Run"/> says what the palette does afterwards.</summary>
public sealed class PaletteAction {
    public PaletteAction(string title, Func<PaletteOutcome> run) {
        Title = title;
        Run = run;
    }

    public string Title { get; }
    public Func<PaletteOutcome> Run { get; }

    /// <summary>An action that copies <paramref name="text"/> and closes the palette.</summary>
    public static PaletteAction Copy(string title, string text) => new(title, () => PaletteOutcome.Copy(text));
}

public enum PaletteOutcomeKind {
    /// <summary>Close the palette.</summary>
    Close,

    /// <summary>Leave the palette open as it is.</summary>
    Stay,

    /// <summary>Put <see cref="PaletteOutcome.Text"/> on the clipboard and close.</summary>
    Copy,
}

/// <summary>What the palette does after an action ran.</summary>
public readonly struct PaletteOutcome {
    private PaletteOutcome(PaletteOutcomeKind kind, string? text) {
        Kind = kind;
        Text = text;
    }

    public PaletteOutcomeKind Kind { get; }
    public string? Text { get; }

    public static PaletteOutcome Close => new(PaletteOutcomeKind.Close, null);
    public static PaletteOutcome Stay => new(PaletteOutcomeKind.Stay, null);
    public static PaletteOutcome Copy(string text) => new(PaletteOutcomeKind.Copy, text);
}

/// <summary>
/// A second list on top of the main one, from which an item's value is picked: the scenes of Open Scene, the open
/// windows of Close Window. Its items are fetched when the page opens.
/// </summary>
public sealed class PalettePage {
    public PalettePage(string title, Func<IReadOnlyList<PaletteItem>> getItems) {
        Title = title;
        GetItems = getItems;
    }

    public string Title { get; }
    public Func<IReadOnlyList<PaletteItem>> GetItems { get; }

    /// <summary>Shown in the empty search field while the page is open.</summary>
    public string? Placeholder { get; init; }
}

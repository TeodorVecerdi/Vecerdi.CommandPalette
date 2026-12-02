using System;
using System.Collections.Generic;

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

    public PaletteIcon Icon { get; init; }

    /// <summary>What the item can do, the default first. Empty when the item opens a <see cref="Page"/>.</summary>
    public IReadOnlyList<PaletteAction> Actions { get; init; } = [];

    /// <summary>The list this item's value is picked from, for an item that needs one before it can run.</summary>
    public PalettePage? Page { get; init; }
}

/// <summary>
/// Something an item can do. By default the palette closes first and the action runs afterwards: an action that opens
/// a window or changes the selection while the palette's own popup is closing breaks other editor windows.
/// </summary>
public sealed class PaletteAction {
    public PaletteAction(string title, Action run) {
        Title = title;
        Run = run;
    }

    public string Title { get; }
    public Action Run { get; }

    /// <summary>Run at once and leave the palette open, for an action whose effect shows in the palette itself.</summary>
    public bool KeepOpen { get; init; }

    /// <summary>Set on an action made by <see cref="Copy"/>: the text it puts on the clipboard.</summary>
    public string? CopyText { get; private init; }

    /// <summary>An action that copies <paramref name="text"/> and closes the palette.</summary>
    public static PaletteAction Copy(string title, string text) => new(title, () => { }) { CopyText = text };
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

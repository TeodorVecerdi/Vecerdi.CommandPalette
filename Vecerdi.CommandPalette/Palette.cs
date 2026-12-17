using System;
using System.Collections.Generic;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Vecerdi.CommandPalette.Values;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The palette's providers and what it remembers. Register a provider from an <c>[InitializeOnLoadMethod]</c>; the
/// ones the package ships with are registered here.
/// </summary>
[NoAutoStaticsCleanup]
public static class Palette {
    /// <summary>Per user and per project, and never committed: Unity's UserSettings folder is ignored by convention.</summary>
    private const string RecencyPath = "UserSettings/CommandPalette.Recent.txt";

    private static readonly CommandsProvider s_Commands = new();
    private static readonly SettingsPagesProvider s_SettingsPages = new();
    private static readonly MenuItemsProvider s_MenuItems = new();
    private static readonly AssetsProvider s_Assets = new();
    private static readonly List<IPaletteListProvider> s_RegisteredListProviders = [];

    // The first provider that reads the query answers it, so the narrower readings come first.
    private static readonly List<IPaletteValueProvider> s_ValueProviders = [
        new ColourProvider(),
        new TailwindProvider(() => PaletteSettings.PixelsPerRem),
        new DimensionsProvider(),
        new QuantityProvider(() => PaletteSettings.PixelsPerRem, () => PaletteSettings.FramesPerSecond),
    ];

    private static PaletteRecency? s_Recency;

    public static void Register(IPaletteListProvider provider) => s_RegisteredListProviders.Add(provider);
    public static void Register(IPaletteValueProvider provider) => s_ValueProviders.Add(provider);

    internal static PaletteRecency Recency => s_Recency ??= LoadRecency();

    /// <summary>A search over the providers as they are now, for a palette that is opening.</summary>
    internal static PaletteSearch CreateSearch() {
        // The order here is the order of sections whose best matches tie.
        var providers = new List<IPaletteListProvider> { s_Commands };
        providers.AddRange(s_RegisteredListProviders);
        if (PaletteSettings.SearchSettingsPages) providers.Add(s_SettingsPages);
        if (PaletteSettings.SearchMenuItems) providers.Add(s_MenuItems);
        if (PaletteSettings.SearchAssets) providers.Add(s_Assets);

        foreach (var provider in providers) {
            (provider as IPaletteRefreshable)?.Refresh();
        }

        return new PaletteSearch(providers, s_ValueProviders, Recency);
    }

    private static PaletteRecency LoadRecency() {
        var recency = new PaletteRecency();
        try {
            if (File.Exists(RecencyPath)) recency.Load(File.ReadAllLines(RecencyPath));
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Debug.LogWarning($"Command Palette: could not read {RecencyPath}; recent items start empty. {ex.Message}");
        }

        recency.Changed += () => {
            try {
                File.WriteAllLines(RecencyPath, recency.Ids);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Debug.LogWarning($"Command Palette: could not write {RecencyPath}. {ex.Message}");
            }
        };
        return recency;
    }
}

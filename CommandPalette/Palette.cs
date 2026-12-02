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

    private static readonly List<IPaletteListProvider> s_ListProviders = [
        new CommandsProvider(),
        new SettingsPagesProvider(),
        new MenuItemsProvider(),
        new AssetsProvider(),
    ];

    // The first provider that reads the query answers it, so the narrower readings come first.
    private static readonly List<IPaletteValueProvider> s_ValueProviders = [
        new ColourProvider(),
        new TailwindProvider(() => PixelsPerRem),
        new DimensionsProvider(),
        new QuantityProvider(() => PixelsPerRem, () => FramesPerSecond),
    ];

    /// <summary>How many pixels one rem is, for the unit conversions.</summary>
    public static double PixelsPerRem { get; set; } = 16.0;

    /// <summary>The frame rate that frames and timecodes convert at.</summary>
    public static double FramesPerSecond { get; set; } = 60.0;
    private static PaletteRecency? s_Recency;

    public static void Register(IPaletteListProvider provider) => s_ListProviders.Add(provider);
    public static void Register(IPaletteValueProvider provider) => s_ValueProviders.Add(provider);

    internal static PaletteRecency Recency => s_Recency ??= LoadRecency();

    /// <summary>A search over the providers as they are now, for a palette that is opening.</summary>
    internal static PaletteSearch CreateSearch() {
        foreach (var provider in s_ListProviders) {
            (provider as IPaletteRefreshable)?.Refresh();
        }

        return new PaletteSearch(s_ListProviders, s_ValueProviders, Recency);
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

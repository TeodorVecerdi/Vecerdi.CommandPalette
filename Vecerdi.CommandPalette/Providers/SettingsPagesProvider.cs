using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The pages of Project Settings and Preferences, opened directly. Listed once per code load: asking the editor for
/// its settings providers constructs every one of them.
/// </summary>
/// <remarks>
/// The list comes from an internal method (<c>SettingsService.FetchSettingsProviders</c>). Without it this provider
/// has nothing to offer; the two windows are still reachable as menu items.
/// </remarks>
[NoAutoStaticsCleanup]
internal sealed class SettingsPagesProvider : IPaletteListProvider {
    private static readonly MethodInfo? s_FetchProviders = typeof(SettingsService).GetMethod(
        "FetchSettingsProviders", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

    private List<PaletteItem>? m_Items;

    public string Section => "Settings";
    public int Weight => 120;
    public bool ShowWhenEmpty => false;

    public IReadOnlyList<PaletteItem> GetItems() => m_Items ??= List();

    private static List<PaletteItem> List() {
        var items = new List<PaletteItem>();
        if (s_FetchProviders is null) return items;

        IEnumerable<SettingsProvider> providers;
        try {
            providers = ((IEnumerable<SettingsProvider>)s_FetchProviders.Invoke(null, null)!).ToList();
        } catch (Exception ex) when (ex is TargetInvocationException or InvalidCastException) {
            return items;
        }

        foreach (var provider in providers.OrderBy(provider => provider.scope).ThenBy(provider => provider.settingsPath, StringComparer.OrdinalIgnoreCase)) {
            var path = provider.settingsPath;
            var scope = provider.scope;

            // "Project/Player", "Preferences/Analysis/Profiler": the page's own name is what gets typed and matched, and
            // the window and group it sits under are shown after it.
            var parts = path.Split('/');
            var window = scope == SettingsScope.Project ? "Project Settings" : "Preferences";
            items.Add(new PaletteItem($"settings:{scope}:{path}", parts[^1]) {
                Subtitle = string.Join(" › ", new[] { window }.Concat(parts[1..^1])),
                Icon = PaletteIcon.Editor("d_SettingsIcon"),
                Actions = [
                    new PaletteAction("Open settings page", () => {
                        if (scope == SettingsScope.Project) SettingsService.OpenProjectSettings(path);
                        else SettingsService.OpenUserPreferences(path);
                    }),
                ],
            });
        }

        return items;
    }
}

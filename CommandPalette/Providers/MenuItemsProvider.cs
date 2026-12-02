using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Vecerdi.CommandPalette;

/// <summary>
/// Every entry of the editor's main menu, run through <see cref="EditorApplication.ExecuteMenuItem"/>: the editor's
/// own, every package's and the project's. Listed when the palette opens.
/// </summary>
/// <remarks>
/// The editor only lists its menus through an internal method (<c>Menu.GetMenuItems</c>, one top-level menu at a
/// time). If that is ever gone, the entries declared in C# with <see cref="MenuItem"/> are still found, and the
/// editor's built-in ones (File, Edit and so on) are not.
/// </remarks>
[NoAutoStaticsCleanup]
internal sealed class MenuItemsProvider : IPaletteListProvider, IPaletteRefreshable {
    private static readonly string[] s_BuiltInMenus = ["File", "Edit", "Assets", "GameObject", "Component", "Window", "Help"];

    /// <summary>A shortcut written after a menu path: a space, then modifier characters and a key ("Tools/Thing %#t", "Edit/Play _F5").</summary>
    private static readonly Regex s_Shortcut = new(@"\s+[%#&_^][^\s/]*$", RegexOptions.CultureInvariant);

    private static readonly MethodInfo? s_GetMenuItems = typeof(Menu).GetMethod(
        "GetMenuItems", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, [typeof(string), typeof(bool), typeof(bool)], null);

    private List<PaletteItem>? m_Items;

    public string Section => "Menu";
    public int Weight => 100;
    public bool ShowWhenEmpty => false;

    public IReadOnlyList<PaletteItem> GetItems() => m_Items ??= List();

    /// <summary>Menus change as packages and scripts add entries, so list them again each time the palette opens.</summary>
    public void Refresh() => m_Items = null;

    private static List<PaletteItem> List() {
        var declared = TypeCache.GetMethodsWithAttribute<MenuItem>()
            .SelectMany(method => method.GetCustomAttributes<MenuItem>())
            .Where(item => !item.validate)
            .Select(item => s_Shortcut.Replace(item.menuItem, ""))
            .Where(IsMainMenuPath)
            .ToList();

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        if (s_GetMenuItems is not null) {
            // The top-level menus aren't listed anywhere either: the built-in ones, and those the declared entries use.
            foreach (var menu in s_BuiltInMenus.Concat(declared.Select(path => path[..path.IndexOf('/')])).Distinct()) {
                try {
                    foreach (var entry in (Array)s_GetMenuItems.Invoke(null, [menu, false, false])!) {
                        if (entry.GetType().GetProperty("path")?.GetValue(entry) is string path && IsMainMenuPath(path)) paths.Add(s_Shortcut.Replace(path, ""));
                    }
                } catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or InvalidCastException) {
                    // An editor version whose internal listing behaves differently: fall back to the declared entries.
                    paths.UnionWith(declared.Where(path => path.StartsWith(menu + "/", StringComparison.Ordinal)));
                }
            }
        } else {
            paths.UnionWith(declared);
        }

        // The entry's own name is what gets typed and matched; the menus it sits under are shown after it.
        return paths.Select(path => new PaletteItem("menu:" + path, path[(path.LastIndexOf('/') + 1)..]) {
            Subtitle = path[..path.LastIndexOf('/')].Replace("/", " › "),
            Icon = PaletteIcon.Editor("d__Menu"),
            Actions = [
                new PaletteAction("Run menu item", () => EditorApplication.ExecuteMenuItem(path)),
                PaletteAction.Copy("Copy menu path", path),
            ],
        }).ToList();
    }

    /// <summary>
    /// A path with a menu and an entry, in the main menu: not a context menu of a component or an asset. The project's
    /// own scripts under Component are left out as well: there is one per MonoBehaviour, and the scripts are found as
    /// assets.
    /// </summary>
    private static bool IsMainMenuPath(string path) =>
        path.IndexOf('/') > 0
        && !path.StartsWith("CONTEXT/", StringComparison.Ordinal)
        && !path.StartsWith("internal:", StringComparison.Ordinal)
        && !path.StartsWith("Component/Scripts/", StringComparison.Ordinal);
}

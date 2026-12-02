using System;
using System.Collections.Generic;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Vecerdi.CommandPalette;

/// <summary>
/// Every asset under <c>Assets/</c> (and, as a setting, in packages), by file name. There is no index to keep: the names are read from the asset
/// database when first needed and again after an import, and the palette's matcher scans them on each keystroke
/// (a few milliseconds for a few thousand assets; see #680).
/// </summary>
[NoAutoStaticsCleanup]
internal sealed class AssetsProvider : IPaletteListProvider {
    private static bool s_Stale = true;

    private List<PaletteItem> m_Items = [];
    private bool m_IncludesPackages;

    public string Section => "Assets";
    public int Weight => 0;
    public bool ShowWhenEmpty => false;

    public IReadOnlyList<PaletteItem> GetItems() {
        var includePackages = PaletteSettings.SearchPackageAssets;
        if (!s_Stale && includePackages == m_IncludesPackages) return m_Items;

        s_Stale = false;
        m_IncludesPackages = includePackages;
        m_Items = [];
        foreach (var path in AssetDatabase.GetAllAssetPaths()) {
            // Folders are listed too; they have no extension, and nothing to open.
            var wanted = path.StartsWith("Assets/", StringComparison.Ordinal) || includePackages && path.StartsWith("Packages/", StringComparison.Ordinal);
            if (!wanted || !Path.HasExtension(path)) continue;

            m_Items.Add(new PaletteItem("asset:" + AssetDatabase.AssetPathToGUID(path), Path.GetFileNameWithoutExtension(path)) {
                Subtitle = path,
                Icon = PaletteIcon.ForAsset(path),
                Actions = [
                    new PaletteAction("Open", () => AssetDatabase.OpenAsset(AssetDatabase.LoadMainAssetAtPath(path))),
                    new PaletteAction("Show in Project", () => {
                        var asset = AssetDatabase.LoadMainAssetAtPath(path);
                        Selection.activeObject = asset;
                        EditorGUIUtility.PingObject(asset);
                    }),
                    PaletteAction.Copy("Copy path", path),
                    PaletteAction.Copy("Copy GUID", AssetDatabase.AssetPathToGUID(path)),
                ],
            });
        }

        return m_Items;
    }

    private sealed class ImportWatcher : AssetPostprocessor {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
            s_Stale = true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Vecerdi.CommandPalette.Settings;
using Object = UnityEngine.Object;

namespace Vecerdi.CommandPalette.PluginSupport;

[NoAutoStaticsCleanup]
internal static class PluginSettingsManager {
    // Providers whose settings are an in-memory default because the settings asset couldn't be written when they
    // registered. CommandPaletteSettings resolves them once the import is done.
    private static readonly HashSet<IPluginSettingsProvider> s_Pending = new();

    internal static Dictionary<IPluginSettingsProvider, ScriptableObject> Settings { get; } = new();

    internal static void Register(IPluginSettingsProvider settingsProvider) {
        Settings[settingsProvider] = GetOrCreateSettings(settingsProvider);
    }

    internal static void ResolvePending() {
        foreach (var provider in s_Pending.ToArray()) {
            var previous = Settings.GetValueOrDefault(provider);
            Register(provider);
            if (previous != null && previous != Settings[provider] && !EditorUtility.IsPersistent(previous)) {
                Object.DestroyImmediate(previous);
            }
        }
    }

    /// <summary>
    /// Returns the provider's settings sub-asset, adding one only when the main asset is loaded and
    /// <see cref="CommandPaletteSettings.CanWriteAssets"/> holds. Otherwise returns an in-memory default and marks the
    /// provider pending, so an import in progress never gets a sub-asset added or the file saved under it.
    /// </summary>
    private static ScriptableObject GetOrCreateSettings(IPluginSettingsProvider settingsProvider) {
        var settingsType = settingsProvider.SettingsType;
        var mainAsset = CommandPaletteSettings.GetOrCreateSettings();
        if (FindSettings(settingsType) is { } existing) {
            s_Pending.Remove(settingsProvider);
            return existing;
        }

        var settings = ScriptableObject.CreateInstance(settingsType);
        settings.name = settingsType.Name;

        if (!EditorUtility.IsPersistent(mainAsset) || !CommandPaletteSettings.CanWriteAssets) {
            settings.hideFlags = HideFlags.DontSave;
            s_Pending.Add(settingsProvider);
            CommandPaletteSettings.ScheduleResolve();
            return settings;
        }

        AssetDatabase.AddObjectToAsset(settings, mainAsset);
        EditorUtility.SetDirty(mainAsset);
        AssetDatabase.SaveAssetIfDirty(mainAsset);
        s_Pending.Remove(settingsProvider);
        return settings;
    }

    // A sub-asset whose script isn't loaded comes back as null; skip it rather than calling GetType on it.
    private static ScriptableObject? FindSettings(Type settingsType) {
        return AssetDatabase.LoadAllAssetsAtPath(CommandPaletteSettings.GetSettingsPath())
            .OfType<ScriptableObject>()
            .FirstOrDefault(asset => asset != null && asset.GetType() == settingsType);
    }

    /// <summary>
    /// Removes sub-assets no registered plugin owns. Does nothing until every provider has its real settings and the
    /// asset database is idle with scripts compiled, and keeps sub-assets whose script isn't loaded: a plugin that failed
    /// to compile or hasn't registered yet would otherwise lose its settings.
    /// </summary>
    internal static void CleanupAssets() {
        if (s_Pending.Count > 0 || !CommandPaletteSettings.CanWriteAssets || EditorUtility.scriptCompilationFailed) {
            return;
        }

        var mainAsset = AssetDatabase.LoadAssetAtPath<CommandPaletteSettings>(CommandPaletteSettings.GetSettingsPath());
        if (mainAsset == null) {
            return;
        }

        var removed = false;
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(CommandPaletteSettings.GetSettingsPath())) {
            if (asset == null || asset == mainAsset || asset is not ScriptableObject scriptableObject || Settings.ContainsValue(scriptableObject)) {
                continue;
            }

            AssetDatabase.RemoveObjectFromAsset(scriptableObject);
            removed = true;
        }

        if (removed) {
            EditorUtility.SetDirty(mainAsset);
            AssetDatabase.SaveAssetIfDirty(mainAsset);
        }
    }
}

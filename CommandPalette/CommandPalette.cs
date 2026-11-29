using System;
using UnityEngine;
using Vecerdi.CommandPalette.PluginSupport;

namespace Vecerdi.CommandPalette;

public static class CommandPalette {
    public static void RegisterPlugin(IPlugin plugin) => PluginManager.Register(plugin);
    public static bool UnregisterPlugin(IPlugin plugin) => PluginManager.Unregister(plugin);
    public static T GetSettings<T>(IPluginSettingsProvider settingsProvider) where T : ScriptableObject => GetRegisteredSettings<T>(settingsProvider);
    public static T GetSettings<T>(IPluginSettingsProvider<T> settingsProvider) where T : ScriptableObject => GetRegisteredSettings<T>(settingsProvider);

    private static T GetRegisteredSettings<T>(IPluginSettingsProvider settingsProvider) where T : ScriptableObject {
        if (PluginSettingsManager.Settings.TryGetValue(settingsProvider, out var settings)) {
            return (T)settings;
        }

        throw new InvalidOperationException($"{settingsProvider.GetType().Name} has no settings yet: register the plugin with {nameof(CommandPalette)}.{nameof(RegisterPlugin)} first.");
    }
}

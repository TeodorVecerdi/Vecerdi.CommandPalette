using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Vecerdi.CommandPalette.Basic.Data;
using Vecerdi.CommandPalette.Basic.Drivers;
using Vecerdi.CommandPalette.Basic.Settings;
using Vecerdi.CommandPalette.Basic.Views;
using Vecerdi.CommandPalette.Core;
using Vecerdi.CommandPalette.PluginSupport;
using Vecerdi.CommandPalette.Resource;
using Vecerdi.CommandPalette.Views;

namespace Vecerdi.CommandPalette.Basic;

[NoAutoStaticsCleanup]
public partial class CommandsPlugin : IPlugin, IResourcePathProvider {
    [InitializeOnLoadMethod]
    private static void InitializePlugin() {
        CommandPalette.RegisterPlugin(s_Plugin);
    }

    private const string ParameterSuffixTexturePath = "Textures/right-chevron.png";

    private static readonly CommandsPlugin s_Plugin = new();
    // Read on use: during an import the palette hands out a default that it replaces once the settings asset loads.
    private static CommandsPluginSettings Settings => CommandPalette.GetSettings(s_Plugin);

    public static IResourcePathProvider ResourcePathProvider => s_Plugin;

    public string Name => "Basic Commands";
    public float PriorityMultiplier => 1.0f;
    public CommandPaletteWindow Window { get; set; } = null!;

    public IEnumerable<ResultEntry> GetResults(Query query) {
        if (string.IsNullOrWhiteSpace(query.Text)) {
            if (CommandPaletteDriver.CommandEntries.Count == 0) {
                return new List<ResultEntry>();
            }

            List<ResultEntry> results = new();

            var count = 0;
            foreach (var entry in CommandPaletteDriver.CommandEntries) {
                if (entry.ShowOnlyWhenSearching || (entry.ValidationMethod != null && entry.ValidationMethod.Invoke(null, null) is not true)) {
                    continue;
                }

                results.Add(CommandToResult(entry, (int)(10.0f * entry.Priority)));
                count++;

                if (count >= MainView.MaxItemCount) {
                    break;
                }
            }

            return results;
        }

        var validCommands = CommandPaletteDriver.CommandEntries.Where(entry => entry.ValidationMethod == null || entry.ValidationMethod.Invoke(null, null) is true).ToList();

        var resultsDisplayName = CommandPaletteScorer.ScoreResults(query.Text, Settings.SearchCutoff, validCommands.Select(entry => entry.DisplayName));
        var resultsShortName = CommandPaletteScorer.ScoreResults(query.Text, Settings.SearchCutoff, validCommands.Select(entry => entry.ShortName));
        var resultDictionary = resultsDisplayName.ToDictionary(extractedResult => extractedResult.Index);

        foreach (var extractedResult in resultsShortName) {
            if (resultDictionary.TryAdd(extractedResult.Index, extractedResult)) continue;
            if (resultDictionary[extractedResult.Index].Score < extractedResult.Score) {
                resultDictionary[extractedResult.Index] = extractedResult;
            }
        }

        var searchResults = resultDictionary.Select(keyValuePair => {
            var command = validCommands[keyValuePair.Key];
            return (Command: command, Score: Mathf.CeilToInt(command.Priority * keyValuePair.Value.Score));
        }).OrderByDescending(t => t.Score).ToList();

        return searchResults.Select(tuple => CommandToResult(tuple.Command, tuple.Score));
    }

    private ResultEntry CommandToResult(CommandEntry commandEntry, int score) {
        return new ResultEntry(
            new ResultDisplaySettings(commandEntry.DisplayName, commandEntry.ShortName, commandEntry.Description, commandEntry.Icon,
                commandEntry.HasParameters ? IconResource.FromResource(ParameterSuffixTexturePath) : default), score,
            entry => ExecuteEntry((CommandEntry)entry.UserData!), ResourcePathProvider) { UserData = commandEntry };
    }

    public bool IsValid(Query query) => true;

    private bool ExecuteEntry(CommandEntry entry) {
        if (entry.HasParameters) {
            if (entry.HasInlineSupport) {
                Window.SwitchToView<InlineParameterValueView>(view => view?.Initialize(entry));
            } else {
                Window.SwitchToView<CommandParameterView>(view => {
                    if (view is not null) {
                        view.Entry = entry;
                    }
                });
            }

            return false;
        }

        // Defer execution until after the palette window has closed. Running the command
        // while the focused popup is being destroyed mid-event-dispatch makes other editor
        // windows process events without a valid current GUIView, which crashes e.g. the
        // hierarchy's TreeViewController (NRE in IterateVisibleItems via MarkHotRegion).
        EditorApplication.delayCall += () => entry.Method.Invoke(null, null);
        return true;
    }

    public string GetResourcePath(string path) {
        return Path.Combine(Path.GetDirectoryName(PathHelper())!.Replace("\\", "/").Replace(Application.dataPath, "Assets"), "EditorResources", path).Replace("\\", "/");
    }

    private static string PathHelper([CallerFilePath] string path = "") => path;
}

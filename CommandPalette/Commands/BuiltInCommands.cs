using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Vecerdi.CommandPalette;

/// <summary>The commands the palette ships with.</summary>
[NoAutoStaticsCleanup]
internal static class BuiltInCommands {
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly MethodInfo? s_ClearConsole = Type.GetType("UnityEditor.LogEntries, UnityEditor")?.GetMethod("Clear", StaticMembers);
    private static readonly MethodInfo? s_GetActiveFolderPath = Type.GetType("UnityEditor.ProjectWindowUtil, UnityEditor")?.GetMethod("GetActiveFolderPath", StaticMembers);
    private static readonly MethodInfo? s_OpenConsolePro = Type.GetType("FlyingWormConsole3.ConsolePro3Window, ConsolePro.Editor")?.GetMethod("CreateWindow", StaticMembers);

    // --- Scenes ---

    [Command(Icon = "d_unitylogo", Priority = 100.0f)]
    private static void OpenScene([Choices(nameof(Scenes), Placeholder = "Scene name…")] string scenePath) {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) {
            EditorSceneManager.OpenScene(scenePath);
        }
    }

    private static IEnumerable<PaletteChoice<string>> Scenes() =>
        AssetDatabase.FindAssets("t:Scene", ["Assets"])
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(path => new PaletteChoice<string>(path, Path.GetFileNameWithoutExtension(path)) { Subtitle = path, Icon = PaletteIcon.Editor("d_unitylogo") });

    [Command(Icon = "d_unitylogo", Priority = 90.0f)]
    private static void ReloadScene() {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) {
            EditorSceneManager.OpenScene(SceneManager.GetActiveScene().path);
        }
    }

    // --- Code ---

    [Command(ShortName = "RC", Description = "Triggers a recompilation of all scripts.", Icon = "d_cs Script Icon", Priority = 50.0f)]
    private static void RecompileCode() {
        // In MSBuild compilation mode (-enable-msbuild) on Unity 6000.7 the public request still runs Bee, which
        // compiles nothing there and empties Library/ScriptAssemblies. That mode has an internal entry point.
        var usesMSBuild = typeof(CompilationPipeline).GetMethod("IsUsingMSBuild", StaticMembers, null, Type.EmptyTypes, null)?.Invoke(null, null) is true;
        var requestMSBuildCompilation = typeof(CompilationPipeline).Assembly
            .GetType("UnityEditor.Scripting.ScriptCompilation.MsBuild.MsBuildCompilationInterface")
            ?.GetMethod("RequestMsBuildScriptCompilation", StaticMembers, null, [typeof(bool), typeof(string)], null);
        if (usesMSBuild && requestMSBuildCompilation is not null) {
            requestMSBuildCompilation.Invoke(null, [false, "Command Palette: Recompile Code"]);
            return;
        }

        CompilationPipeline.RequestScriptCompilation();
    }

    // --- Editor ---

    [Command(Icon = "d_clear", Priority = 40.0f)]
    private static void ClearSelection() {
        Selection.activeObject = null;
    }

    [Command(Title = "Open/Focus Window", ShortName = "OPN", Description = "Opens the window, or focuses it if it is already open.", Icon = "d_UnityEditor.SceneView", Priority = 30.0f)]
    private static void OpenWindow([Choices(nameof(WindowMenuPaths), Placeholder = "Window…")] string menuPath) {
        EditorApplication.ExecuteMenuItem(menuPath);
    }

    private static IEnumerable<PaletteChoice<string>> WindowMenuPaths() => [
        new("Window/General/Game", "Game View"),
        new("Window/General/Scene", "Scene View"),
        new("Window/General/Inspector", "Inspector"),
        new("Window/General/Hierarchy", "Hierarchy"),
        new("Window/General/Console", "Console"),
        new("Window/Package Manager", "Package Manager"),
        new("Window/General/Project", "Project"),
        new("Edit/Project Settings...", "Project Settings"),
        new("Edit/Preferences...", "Preferences"),
        new("File/Build Profiles", "Build Profiles"),
    ];

    [Command(Icon = "d_clear", Priority = 29.5f)]
    private static void CloseWindow([Choices(nameof(OpenWindows), Placeholder = "Window…")] EditorWindow window) {
        if (window != null) window.Close();
    }

    private static IEnumerable<PaletteChoice<EditorWindow>> OpenWindows() =>
        Resources.FindObjectsOfTypeAll<EditorWindow>()
            .Where(window => window is not PaletteWindow)
            .Select(window => new PaletteChoice<EditorWindow>(window, window.titleContent.text.Trim()) {
                Subtitle = window.GetType().FullName,
                Icon = PaletteIcon.FromTexture(window.titleContent.image),
                Key = window.GetType().FullName,
            });

    [Command(AvailableWhen = nameof(IsNotPlaying), Icon = "d_PlayButton")]
    private static void EnterPlayMode() {
        EditorApplication.isPlaying = true;
    }

    [Command(AvailableWhen = nameof(IsPlaying), Icon = "d_PreMatQuad")]
    private static void ExitPlayMode() {
        EditorApplication.isPlaying = false;
    }

    private static bool IsPlaying() => EditorApplication.isPlaying;
    private static bool IsNotPlaying() => !EditorApplication.isPlaying;

    [Command(ShortName = "CLR", AvailableWhen = nameof(CanClearConsole), Icon = "d_Grid.EraserTool")]
    private static void ClearConsoleEntries() {
        s_ClearConsole!.Invoke(null, null);
    }

    private static bool CanClearConsole() => s_ClearConsole is not null;

    [Command(AvailableWhen = nameof(CanCreateFolder), Icon = "d_Folder Icon")]
    private static void CreateFolder() {
        if (s_GetActiveFolderPath!.Invoke(null, null) is not string { Length: > 0 } path) return;

        Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
        ProjectWindowUtil.CreateFolder();
    }

    private static bool CanCreateFolder() => s_GetActiveFolderPath is not null;

    // --- Other packages, when present ---

    [Command(Title = "Open Console Pro 3", AvailableWhen = nameof(HasConsolePro), Icon = "console.infoicon")]
    private static void OpenConsolePro() {
        s_OpenConsolePro!.Invoke(null, null);
    }

    private static bool HasConsolePro() => s_OpenConsolePro is not null;
}

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.UIElements;

namespace Vecerdi.CommandPalette;

/// <summary>How tall the palette's rows are.</summary>
public enum PaletteDensity {
    Compact,
    Default,
    Comfortable,
}

/// <summary>
/// The palette's settings, under Preferences > Command Palette. They are the user's, not the project's, so they
/// live in the editor's preferences and follow the user across projects (#619); nothing is stored in the project.
/// </summary>
public static class PaletteSettings {
    private const string Prefix = "Vecerdi.CommandPalette.";

    public static PaletteDensity Density {
        get => (PaletteDensity)EditorPrefs.GetInt(Prefix + nameof(Density), (int)PaletteDensity.Default);
        set => EditorPrefs.SetInt(Prefix + nameof(Density), (int)value);
    }

    /// <summary>
    /// Whether the palette closes when another window takes the focus. Off keeps it open, to look something up
    /// elsewhere and come back.
    /// </summary>
    public static bool CloseOnFocusLoss {
        get => EditorPrefs.GetBool(Prefix + nameof(CloseOnFocusLoss), true);
        set => EditorPrefs.SetBool(Prefix + nameof(CloseOnFocusLoss), value);
    }

    /// <summary>How many pixels one rem is, for the unit conversions.</summary>
    public static double PixelsPerRem {
        get => Math.Max(0.001, EditorPrefs.GetFloat(Prefix + nameof(PixelsPerRem), 16.0f));
        set => EditorPrefs.SetFloat(Prefix + nameof(PixelsPerRem), (float)value);
    }

    /// <summary>The frame rate that frames and timecodes convert at.</summary>
    public static double FramesPerSecond {
        get => Math.Max(0.001, EditorPrefs.GetFloat(Prefix + nameof(FramesPerSecond), 60.0f));
        set => EditorPrefs.SetFloat(Prefix + nameof(FramesPerSecond), (float)value);
    }

    public static bool SearchMenuItems {
        get => EditorPrefs.GetBool(Prefix + nameof(SearchMenuItems), true);
        set => EditorPrefs.SetBool(Prefix + nameof(SearchMenuItems), value);
    }

    public static bool SearchSettingsPages {
        get => EditorPrefs.GetBool(Prefix + nameof(SearchSettingsPages), true);
        set => EditorPrefs.SetBool(Prefix + nameof(SearchSettingsPages), value);
    }

    public static bool SearchAssets {
        get => EditorPrefs.GetBool(Prefix + nameof(SearchAssets), true);
        set => EditorPrefs.SetBool(Prefix + nameof(SearchAssets), value);
    }

    /// <summary>Whether the asset search also covers the assets of packages, which in most projects outnumber the project's own.</summary>
    public static bool SearchPackageAssets {
        get => EditorPrefs.GetBool(Prefix + nameof(SearchPackageAssets), false);
        set => EditorPrefs.SetBool(Prefix + nameof(SearchPackageAssets), value);
    }

    [SettingsProvider]
    private static SettingsProvider CreateProvider() => new("Preferences/Command Palette", SettingsScope.User) {
        label = "Command Palette",
        keywords = new HashSet<string> { "palette", "command", "density", "focus", "rem", "frame rate", "menu", "assets" },
        activateHandler = (_, root) => {
            root.style.paddingLeft = 10.0f;
            root.style.paddingRight = 6.0f;
            root.style.paddingTop = 2.0f;

            var title = new Label("Command Palette");
            title.style.fontSize = 19.0f;
            title.style.unityFontStyleAndWeight = UnityEngine.FontStyle.Bold;
            title.style.marginBottom = 10.0f;
            root.Add(title);

            root.Add(Header("Look"));
            var density = new EnumField("Row density", Density);
            density.RegisterValueChangedCallback(evt => Density = (PaletteDensity)evt.newValue);
            root.Add(density);
            root.Add(Toggle("Close when it loses focus", "Off keeps the palette open while you use another window.", CloseOnFocusLoss, value => CloseOnFocusLoss = value));

            root.Add(Header("Search"));
            root.Add(Toggle("Menu items", "Every entry of the editor's main menu.", SearchMenuItems, value => SearchMenuItems = value));
            root.Add(Toggle("Settings pages", "The pages of Project Settings and Preferences.", SearchSettingsPages, value => SearchSettingsPages = value));
            root.Add(Toggle("Assets", "Every asset under Assets, by file name.", SearchAssets, value => SearchAssets = value));
            root.Add(Toggle("Assets in packages", "Also the assets of installed packages.", SearchPackageAssets, value => SearchPackageAssets = value));

            root.Add(Header("Conversions"));
            root.Add(Number("Pixels per rem", "For px, rem and Tailwind sizes.", PixelsPerRem, value => PixelsPerRem = value));
            root.Add(Number("Frames per second", "For frames and timecodes.", FramesPerSecond, value => FramesPerSecond = value));
        },
    };

    private static Label Header(string text) {
        var header = new Label(text);
        header.style.unityFontStyleAndWeight = UnityEngine.FontStyle.Bold;
        header.style.marginTop = 10.0f;
        header.style.marginBottom = 2.0f;
        return header;
    }

    private static Toggle Toggle(string label, string tooltip, bool value, Action<bool> set) {
        var toggle = new Toggle(label) { value = value, tooltip = tooltip };
        toggle.RegisterValueChangedCallback(evt => set(evt.newValue));
        return toggle;
    }

    private static DoubleField Number(string label, string tooltip, double value, Action<double> set) {
        var field = new DoubleField(label) { value = value, tooltip = tooltip, isDelayed = true };
        field.RegisterValueChangedCallback(evt => {
            // Zero or less can't be divided by; keep what was there.
            if (evt.newValue > 0.0) set(evt.newValue);
            else field.SetValueWithoutNotify(evt.previousValue);
        });
        return field;
    }
}

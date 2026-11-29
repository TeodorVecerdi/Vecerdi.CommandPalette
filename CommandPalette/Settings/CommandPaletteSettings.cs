using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Vecerdi.CommandPalette.PluginSupport;
using Vecerdi.CommandPalette.Resource;

namespace Vecerdi.CommandPalette.Settings;

[NoAutoStaticsCleanup]
public class CommandPaletteSettings : ScriptableObject {
    private static CommandPaletteSettings? s_Fallback;
    private static bool s_ResolveScheduled;
    private static bool s_ResolveGaveUp;

    [SerializeField] private bool m_ClearSearchOnSelection = true;

    [SerializeField, Range(0, 8)]
    private int m_DownSamplePasses = 3;
    [SerializeField, Range(0, 256)]
    private int m_Passes = 8;
    [SerializeField]
    private float m_BlurSize = 1.0f;

    [SerializeField]
    private bool m_EnableTint;
    [SerializeField]
    private float m_TintAmount;
    [SerializeField]
    private Color m_Tint = Color.black;

    [SerializeField]
    private bool m_EnableVibrancy;
    [SerializeField]
    private float m_Vibrancy;

    [SerializeField]
    private bool m_EnableNoise;
    [SerializeField]
    private Texture2D? m_NoiseTexture;

    public bool ClearSearchOnSelection => m_ClearSearchOnSelection;
    public int DownSamplePasses => m_DownSamplePasses;
    public int Passes => m_Passes;
    public float BlurSize => m_BlurSize;
    public bool EnableTint => m_EnableTint;
    public float TintAmount => m_TintAmount;
    public Color Tint => m_Tint;
    public bool EnableVibrancy => m_EnableVibrancy;
    public float Vibrancy => m_Vibrancy;
    public bool EnableNoise => m_EnableNoise;
    public Texture2D? NoiseTexture => m_NoiseTexture;

    internal const string ClearSearchOnSelectionProperty = nameof(m_ClearSearchOnSelection);
    internal const string DownSamplePassesProperty = nameof(m_DownSamplePasses);
    internal const string PassesProperty = nameof(m_Passes);
    internal const string BlurSizeProperty = nameof(m_BlurSize);
    internal const string EnableTintProperty = nameof(m_EnableTint);
    internal const string TintAmountProperty = nameof(m_TintAmount);
    internal const string TintProperty = nameof(m_Tint);
    internal const string EnableVibrancyProperty = nameof(m_EnableVibrancy);
    internal const string VibrancyProperty = nameof(m_Vibrancy);
    internal const string EnableNoiseProperty = nameof(m_EnableNoise);
    internal const string NoiseTextureProperty = nameof(m_NoiseTexture);

    internal static string GetSettingsPath() {
        return "Assets/Settings/CommandPaletteSettings.asset";
    }

    /// <summary>Whether the asset database may be written to: no import or script compilation is running.</summary>
    internal static bool CanWriteAssets => !EditorApplication.isUpdating && !EditorApplication.isCompiling;

    /// <summary>
    /// Returns the settings asset, creating it only when no file exists and <see cref="CanWriteAssets"/> holds. Otherwise,
    /// while the file can't be loaded (it isn't imported yet, as on the first open under a new Unity version, or it's broken)
    /// or an import is running, returns an in-memory default and resolves again once the import is done. Creating the asset
    /// then would overwrite a file that is merely unimported. The default is destroyed once the asset loads, so callers that
    /// cache the result and re-fetch on null pick the asset up.
    /// </summary>
    internal static CommandPaletteSettings GetOrCreateSettings() {
        var settings = AssetDatabase.LoadAssetAtPath<CommandPaletteSettings>(GetSettingsPath());
        if (settings != null) {
            ReleaseFallback();
            return settings;
        }

        if (!CanWriteAssets || File.Exists(GetSettingsPath())) {
            ScheduleResolve();
            return GetFallback();
        }

        settings = CreateInstance<CommandPaletteSettings>();

        var folderPath = Path.GetDirectoryName(GetSettingsPath());
        if (!Directory.Exists(folderPath)) {
            Directory.CreateDirectory(folderPath!);
        }

        AssetDatabase.CreateAsset(settings, GetSettingsPath());
        AssetDatabase.SaveAssetIfDirty(settings);
        ReleaseFallback();
        return settings;
    }

    internal static void ScheduleResolve() {
        if (s_ResolveScheduled || s_ResolveGaveUp) {
            return;
        }

        s_ResolveScheduled = true;
        EditorApplication.delayCall += Resolve;
    }

    private static void Resolve() {
        s_ResolveScheduled = false;
        if (s_ResolveGaveUp) {
            return;
        }

        if (!CanWriteAssets) {
            ScheduleResolve();
            return;
        }

        if (!EditorUtility.IsPersistent(GetOrCreateSettings())) {
            // Idle, the file exists, and it still doesn't load: it's broken, not unimported. Keep the defaults and leave the
            // file alone rather than retrying every editor tick.
            s_ResolveGaveUp = true;
            Debug.LogWarning($"Command Palette: {GetSettingsPath()} exists but can't be loaded, so the palette uses default settings until the next domain reload. Fix the file, or delete it to recreate it.");
            return;
        }

        PluginSettingsManager.ResolvePending();
    }

    private static CommandPaletteSettings GetFallback() {
        if (s_Fallback == null) {
            s_Fallback = CreateInstance<CommandPaletteSettings>();
            s_Fallback.hideFlags = HideFlags.DontSave;
        }

        return s_Fallback;
    }

    private static void ReleaseFallback() {
        if (s_Fallback != null) {
            DestroyImmediate(s_Fallback);
        }

        s_Fallback = null;
    }

    internal static SerializedObject GetSerializedSettings() {
        return new SerializedObject(GetOrCreateSettings());
    }

    private void Reset() {
        m_NoiseTexture = ResourceLoader.Load<Texture2D>("Textures/BlueNoise/LDR_RGBA_4.png");
    }
}

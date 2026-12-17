using UnityEditor;
using UnityEngine;

namespace Vecerdi.CommandPalette;

/// <summary>An item's icon: one of the editor's own icons by name, or a texture.</summary>
public readonly struct PaletteIcon {
    private readonly string? m_EditorIconName;
    private readonly Texture? m_Texture;
    private readonly string? m_AssetPath;

    private PaletteIcon(string? editorIconName, Texture? texture, string? assetPath = null) {
        m_EditorIconName = editorIconName;
        m_Texture = texture;
        m_AssetPath = assetPath;
    }

    /// <summary>An icon the editor ships, by the name <see cref="EditorGUIUtility.IconContent(string)"/> takes, such as <c>d_unitylogo</c>.</summary>
    public static PaletteIcon Editor(string name) => new(name, null);

    public static PaletteIcon FromTexture(Texture? texture) => new(null, texture);

    /// <summary>The icon the Project window shows for the asset at <paramref name="path"/>, looked up when the row is drawn.</summary>
    public static PaletteIcon ForAsset(string path) => new(null, null, path);

    public Texture? GetTexture() {
        if (m_Texture != null) return m_Texture;

        if (m_AssetPath is not null) return AssetDatabase.GetCachedIcon(m_AssetPath);
        if (string.IsNullOrEmpty(m_EditorIconName)) return null;

        // FindTexture is silent about a name it doesn't know but misses some icons that IconContent finds.
        var texture = EditorGUIUtility.FindTexture(m_EditorIconName);
        return texture != null ? texture : EditorGUIUtility.IconContent(m_EditorIconName).image;
    }
}

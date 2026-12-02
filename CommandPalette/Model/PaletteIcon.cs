using UnityEditor;
using UnityEngine;

namespace Vecerdi.CommandPalette;

/// <summary>An item's icon: one of the editor's own icons by name, or a texture.</summary>
public readonly struct PaletteIcon {
    private readonly string? m_EditorIconName;
    private readonly Texture? m_Texture;

    private PaletteIcon(string? editorIconName, Texture? texture) {
        m_EditorIconName = editorIconName;
        m_Texture = texture;
    }

    /// <summary>An icon the editor ships, by the name <see cref="EditorGUIUtility.IconContent(string)"/> takes, such as <c>d_unitylogo</c>.</summary>
    public static PaletteIcon Editor(string name) => new(name, null);

    public static PaletteIcon FromTexture(Texture? texture) => new(null, texture);

    public Texture? GetTexture() {
        if (m_Texture != null) return m_Texture;

        if (string.IsNullOrEmpty(m_EditorIconName)) return null;

        // FindTexture is silent about a name it doesn't know but misses some icons that IconContent finds.
        return EditorGUIUtility.FindTexture(m_EditorIconName) ?? EditorGUIUtility.IconContent(m_EditorIconName).image;
    }
}

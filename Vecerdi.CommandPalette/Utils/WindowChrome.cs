using System;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;

namespace Vecerdi.CommandPalette.Utils;

/// <summary>
/// Rounded corners and a shadow for a popup editor window. Unity clears a popup to an opaque rectangle, so neither
/// can be drawn from inside the window; on Windows 11 the compositor adds both when asked. Elsewhere this does
/// nothing and the window stays a plain rectangle.
/// </summary>
internal static class WindowChrome {
    /// <summary>
    /// Ask the compositor to round the corners of <paramref name="window"/> and outline it in
    /// <paramref name="border"/>. Call once the window is shown and focused. False when it couldn't be asked.
    /// </summary>
    public static bool Round(EditorWindow window, Color32 border) {
#if UNITY_EDITOR_WIN
        try {
            // Unity doesn't expose a window's handle. The popup was just focused, so it is the thread's active window;
            // check its size before touching it, in case focus went elsewhere.
            var handle = GetActiveWindow();
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect)) return false;

            var expectedWidth = window.position.width * EditorGUIUtility.pixelsPerPoint;
            if (Math.Abs(rect.Right - rect.Left - expectedWidth) > 2.0f) return false;

            var round = CornerRound;
            if (DwmSetWindowAttribute(handle, WindowCornerPreference, ref round, sizeof(int)) != 0) return false;

            // A COLORREF is 0x00BBGGRR.
            var colour = border.r | border.g << 8 | border.b << 16;
            _ = DwmSetWindowAttribute(handle, BorderColour, ref colour, sizeof(int));
            return true;
        } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
            // Before Windows 11 there is nothing to ask.
        }
#endif

        return false;
    }

#if UNITY_EDITOR_WIN
    private const int WindowCornerPreference = 33;
    private const int BorderColour = 34;
    private const int CornerRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
#endif
}

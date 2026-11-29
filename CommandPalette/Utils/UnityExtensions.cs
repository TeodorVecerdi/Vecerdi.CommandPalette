using System;
using System.Linq;
using System.Reflection;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Vecerdi.CommandPalette.Utils;

[NoAutoStaticsCleanup]
public static class UnityExtensions {
    private static Type? s_ContainerWinType;
    private static FieldInfo s_ShowModeField = null!;
    private static PropertyInfo s_PositionProperty = null!;

    public static Object GetEditorMainWindow() {
        if (s_ContainerWinType == null) {
            s_ContainerWinType = TypeCache.GetTypesDerivedFrom<ScriptableObject>().FirstOrDefault(t => t.Name == "ContainerWindow");
            if (s_ContainerWinType == null)
                throw new MissingMemberException("Can't find internal type ContainerWindow. Maybe something has changed inside Unity");
            s_ShowModeField = s_ContainerWinType.GetField("m_ShowMode", BindingFlags.NonPublic | BindingFlags.Instance)!;
            s_PositionProperty = s_ContainerWinType.GetProperty("position", BindingFlags.Public | BindingFlags.Instance)!;
            if (s_ShowModeField == null || s_PositionProperty == null)
                throw new MissingFieldException("Can't find internal fields 'm_ShowMode' or 'position'. Maybe something has changed inside Unity");
        }

        var windows = Resources.FindObjectsOfTypeAll(s_ContainerWinType);
        foreach (var win in windows) {
            if (s_ShowModeField.GetValue(win) is 4) {
                return win;
            }
        }

        throw new NotSupportedException("Can't find internal main window. Maybe something has changed inside Unity");
    }

    public static Rect GetEditorMainWindowPos(Object window) {
        // Unity's == null also catches a destroyed window, which ThrowIfNull would let through.
#pragma warning disable CA1510
        if (window == null) {
            throw new ArgumentNullException(nameof(window));
        }
#pragma warning restore CA1510

        return s_PositionProperty.GetValue(window, null) is Rect position
            ? position
            : throw new MissingMemberException("Can't read the main window's internal 'position'. Maybe something has changed inside Unity");
    }
}

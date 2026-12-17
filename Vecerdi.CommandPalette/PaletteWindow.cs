using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Vecerdi.CommandPalette.Utils;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The palette's window (#680): a search field, the sections <see cref="PaletteSearch"/> returns, and a footer naming
/// what Enter does. Whether it closes when it loses focus is a setting.
/// </summary>
[NoAutoStaticsCleanup]
public sealed class PaletteWindow : EditorWindow {
    private const string StyleSheetGuid = "6f1d2b7c9a3e4f58b0c4d7e1a2f39b60";
    private const string DefaultPlaceholder = "Search commands, or type a value…";
    private const float Width = 640.0f;
    private const float TopOffset = 200.0f;
    private const float ActionRowHeight = 26.0f;

    // The heights of everything stacked in the window. They are set from here, not from the stylesheet, because the
    // window's own height is worked out from them the moment the results change: waiting for a layout pass to
    // measure the content means resizing a frame late, from inside a repaint.
    private const float HeadHeight = 46.0f;
    private const float FootHeight = 30.0f;
    private const float ListMaxHeight = 372.0f;
    private const float ListPaddingTop = 4.0f;
    private const float ListPaddingBottom = 8.0f;
    private const float SectionHeight = 14.0f;
    private const float SectionMarginTop = 8.0f;
    private const float SectionMarginBottom = 3.0f;
    private const float CardHeight = 96.0f;
    private const float CardMarginTop = 2.0f;
    private const float CardMarginBottom = 4.0f;
    private const float EmptyHeight = 64.0f;

    private static float RowHeight => PaletteSettings.Density switch {
        PaletteDensity.Compact => 24.0f,
        PaletteDensity.Comfortable => 38.0f,
        _ => 30.0f,
    };

    /// <summary>The modifier of the palette's own shortcuts, as this platform's keyboards label it.</summary>
    private static readonly string s_ModifierKey = Application.platform == RuntimePlatform.OSXEditor ? "⌘" : "Ctrl";

    /// <summary>Something the selection can rest on: an item's row, or a value's card.</summary>
    private sealed record Selectable(VisualElement Element, PaletteItem? Item, PaletteValue? Value);

    private static readonly PaletteIcon s_FallbackIcon = PaletteIcon.Editor("d_CustomTool");
    private static StyleSheet? s_StyleSheet;

    private PaletteSearch m_Search = null!;
    private readonly List<Selectable> m_Selectables = [];
    private PalettePage? m_Page;
    private int m_Selected;
    private bool m_ActionsOpen;
    private int m_SelectedAction;
    private float m_ContentHeight;
    private float m_ListMinHeight;

    // Not kept across a script reload, unlike the window: its content is gone by then.
    [NonSerialized] private bool m_Built;

    private Label m_Crumb = null!;
    private TextField m_Field = null!;
    private ScrollView m_List = null!;
    private VisualElement m_Actions = null!;
    private Label m_Hint = null!;
    private Label m_Primary = null!;

    [MenuItem("Tools/Command Palette &]")]
    private static void Open() {
        // Pressing the shortcut again starts over: a palette left open in the background is replaced, not toggled.
        foreach (var open in Resources.FindObjectsOfTypeAll<PaletteWindow>()) {
            open.Close();
        }

        var window = CreateInstance<PaletteWindow>();
        window.titleContent = new GUIContent("Command Palette");
        window.position = PlaceInMainWindow(HeadHeight + ListMaxHeight + FootHeight);
        // The window gets its content, and with it its real height, before it is shown. Sized afterwards, it is drawn
        // once at the height above and then jumps, and Unity 7 reports that frame as an error (the panel no longer
        // covers the window's viewport). Unity 7 also calls CreateGUI from inside ShowPopup, while the window has a
        // host view without a window: assigning the position there throws.
        window.Build();
        window.ShowPopup();
        window.Focus();
    }

    /// <summary>Centred near the top of the main editor window, wherever that is right now.</summary>
    private static Rect PlaceInMainWindow(float height) {
        var main = UnityExtensions.GetEditorMainWindowPos(UnityExtensions.GetEditorMainWindow());
        return new Rect(main.x + 0.5f * (main.width - Width), main.y + TopOffset, Width, height);
    }

    // Unity's entry point. A palette that Open made has its content already; one that Unity brings back itself (after
    // a script reload) gets it here.
    private void CreateGUI() => Build();

    private void Build() {
        if (m_Built) return;
        m_Built = true;

        m_Search = Palette.CreateSearch();

        if (s_StyleSheet == null) s_StyleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(StyleSheetGuid));

        var root = rootVisualElement;
        root.AddToClassList("palette");
        if (s_StyleSheet != null) root.styleSheets.Add(s_StyleSheet);

        var head = new VisualElement();
        head.AddToClassList("palette__head");
        head.style.height = HeadHeight;
        m_Crumb = new Label();
        m_Crumb.AddToClassList("palette__crumb");
        m_Field = new TextField();
        m_Field.AddToClassList("palette__field");
        m_Field.RegisterValueChangedCallback(_ => {
            m_Selected = 0;
            m_ActionsOpen = false;
            Rebuild();
        });
        head.Add(m_Crumb);
        head.Add(m_Field);

        m_List = new ScrollView(ScrollViewMode.Vertical);
        m_List.AddToClassList("palette__list");
        m_List.style.maxHeight = ListMaxHeight;
        m_List.contentContainer.style.paddingTop = ListPaddingTop;
        m_List.contentContainer.style.paddingBottom = ListPaddingBottom;

        var foot = new VisualElement();
        foot.AddToClassList("palette__foot");
        foot.style.height = FootHeight;
        m_Hint = new Label();
        m_Primary = new Label();
        m_Primary.AddToClassList("palette__primary");
        var spacer = new VisualElement();
        spacer.AddToClassList("palette__spacer");
        foot.Add(m_Hint);
        foot.Add(spacer);
        foot.Add(m_Primary);
        foot.Add(Key("↵"));
        var more = new Label("Actions");
        more.AddToClassList("palette__more");
        foot.Add(more);
        foot.Add(Key(s_ModifierKey));
        foot.Add(Key("K"));

        m_Actions = new VisualElement();
        m_Actions.AddToClassList("palette__actions");

        root.Add(head);
        root.Add(m_List);
        root.Add(foot);
        root.Add(m_Actions);

        // The one keyboard path: before the text field sees the key.
        root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

        // UI Toolkit also turns Enter, Escape and the arrows into navigation events of their own. Left alone, each
        // Enter moves the focus between the text field and its input, so every other page opened without a caret.
        root.RegisterCallback<NavigationSubmitEvent>(Swallow, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationCancelEvent>(Swallow, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);

        // The caret belongs in the search field for as long as the palette is the focused window. Whatever takes the
        // focus away (Enter's default handling does, after this window's own handler has run) gets it put back on
        // the next update.
        m_Field.RegisterCallback<FocusOutEvent>(_ => FocusFieldSoon());

        Rebuild();

        // Runs once the window is shown: the caret and the window's corners need a window to exist.
        m_Field.schedule.Execute(() => {
            m_Field.Focus();
            rootVisualElement.EnableInClassList("palette--square", !WindowChrome.Round(this, new Color32(20, 20, 20, 255)));
            FitHeight();
        });
    }

    private void OnLostFocus() {
        if (!PaletteSettings.CloseOnFocusLoss) return;

        // Not from inside the focus change itself: closing a popup while the editor is still moving the focus has
        // crashed other windows before (see Run).
        EditorApplication.delayCall += () => {
            if (this != null && focusedWindow != this) Close();
        };
    }

    private void FocusFieldSoon() {
        m_Field.schedule.Execute(() => {
            if (focusedWindow == this) m_Field.Focus();
        });
    }

    private void Swallow(EventBase evt) {
        evt.StopImmediatePropagation();
        rootVisualElement.focusController?.IgnoreEvent(evt);
    }

    // --- Building the list ---

    private void Rebuild() {
        var sections = m_Search.Search(m_Field.value, m_Page);

        m_List.Clear();
        m_Selectables.Clear();
        m_ContentHeight = ListPaddingTop + ListPaddingBottom;

        var rowHeight = RowHeight;
        foreach (var section in sections) {
            var header = new Label(section.Title);
            header.AddToClassList("palette__section");
            header.style.height = SectionHeight;
            header.style.marginTop = SectionMarginTop;
            header.style.marginBottom = SectionMarginBottom;
            m_List.Add(header);
            m_ContentHeight += SectionMarginTop + SectionHeight + SectionMarginBottom;

            if (section.Value is { } value) {
                var card = CreateCard(value);
                card.style.height = CardHeight;
                card.style.marginTop = CardMarginTop;
                card.style.marginBottom = CardMarginBottom;
                Add(card, null, value);
                m_ContentHeight += CardMarginTop + CardHeight + CardMarginBottom;
            }

            foreach (var entry in section.Entries) {
                var row = CreateRow(entry);
                row.style.height = rowHeight;
                Add(row, entry.Item, null);
                m_ContentHeight += rowHeight;
            }
        }

        if (m_Selectables.Count == 0) {
            var empty = new Label(string.IsNullOrWhiteSpace(m_Field.value) ? "Nothing to show." : $"Nothing matches “{m_Field.value.Trim()}”.");
            empty.AddToClassList("palette__empty");
            empty.style.height = EmptyHeight;
            m_List.Add(empty);
            m_ContentHeight += EmptyHeight;
        }

        m_Selected = Mathf.Clamp(m_Selected, 0, Mathf.Max(0, m_Selectables.Count - 1));
        m_Crumb.text = m_Page?.Title ?? "";
        m_Crumb.EnableInClassList("palette__crumb--shown", m_Page is not null);
        m_Field.textEdition.placeholder = m_Page?.Placeholder ?? DefaultPlaceholder;
        m_Hint.text = m_Page is not null ? "Esc: back" : "";

        RefreshSelection();
    }

    private void Add(VisualElement element, PaletteItem? item, PaletteValue? value) {
        var index = m_Selectables.Count;
        element.RegisterCallback<ClickEvent>(_ => {
            m_Selected = index;
            m_ActionsOpen = false;
            Run(0);
        });
        m_Selectables.Add(new Selectable(element, item, value));
        m_List.Add(element);
    }

    private static VisualElement CreateRow(PaletteEntry entry) {
        var item = entry.Item;
        var row = new VisualElement();
        row.AddToClassList("palette__row");

        // Every row gets an icon, so the titles line up and none looks unfinished.
        var texture = item.Icon.GetTexture();
        var icon = new Image { image = texture != null ? texture : s_FallbackIcon.GetTexture(), scaleMode = ScaleMode.ScaleToFit };
        icon.AddToClassList("palette__icon");
        row.Add(icon);

        // The title as runs of matched and unmatched letters, so the matched ones can be styled without markup.
        var title = new VisualElement();
        title.AddToClassList("palette__title");
        var start = 0;
        while (start < item.Title.Length) {
            var matched = Array.IndexOf(entry.MatchedPositions, start) >= 0;
            var end = start + 1;
            while (end < item.Title.Length && Array.IndexOf(entry.MatchedPositions, end) >= 0 == matched) end++;

            // A label drops the white space at its ends, which here is the space between two words.
            var run = new Label(item.Title[start..end].Replace(' ', '\u00A0'));
            run.AddToClassList(matched ? "palette__match" : "palette__text");
            title.Add(run);
            start = end;
        }

        row.Add(title);

        var subtitle = new Label(item.Subtitle ?? "");
        subtitle.AddToClassList("palette__subtitle");
        row.Add(subtitle);

        if (!string.IsNullOrEmpty(item.ShortName)) {
            var shortName = new Label(item.ShortName);
            shortName.AddToClassList("palette__short");
            row.Add(shortName);
        }

        if (item.Page is not null) {
            var chevron = new Label("›");
            chevron.AddToClassList("palette__chevron");
            row.Add(chevron);
        }

        return row;
    }

    private static VisualElement CreateCard(PaletteValue value) {
        var card = new VisualElement();
        card.AddToClassList("palette__card");
        card.Add(Half(new Label(value.Input), value.InputLabel));

        var arrow = new Label("→");
        arrow.AddToClassList("palette__card-arrow");
        card.Add(arrow);

        VisualElement answer;
        if (value.Swatch is { } colour) {
            answer = new VisualElement();
            answer.AddToClassList("palette__swatch");
            answer.style.backgroundColor = colour;
        } else {
            answer = new Label(value.Answer);
        }

        card.Add(Half(answer, value.AnswerLabel));
        return card;

        static VisualElement Half(VisualElement content, string tag) {
            var half = new VisualElement();
            half.AddToClassList("palette__card-half");
            content.AddToClassList("palette__card-big");
            var label = new Label(tag);
            label.AddToClassList("palette__card-tag");
            half.Add(content);
            half.Add(label);
            return half;
        }
    }

    private static Label Key(string text) {
        var key = new Label(text);
        key.AddToClassList("palette__key");
        return key;
    }

    // --- Selection and actions ---

    private Selectable? Current => m_Selected < m_Selectables.Count ? m_Selectables[m_Selected] : null;

    /// <summary>What the selection can do, the default first.</summary>
    private static List<string> ActionTitles(Selectable selectable) {
        if (selectable.Value is { } value) {
            return ["Copy answer", .. value.Forms.Select(form => $"Copy as {form.Name}")];
        }

        var item = selectable.Item!;
        return item.Page is not null ? ["Choose…"] : item.Actions.Select(action => action.Title).ToList();
    }

    private void RefreshSelection() {
        for (var i = 0; i < m_Selectables.Count; i++) {
            m_Selectables[i].Element.EnableInClassList("palette--selected", i == m_Selected);
        }

        var current = Current;
        // The first result sits under its section's header, which ScrollTo would leave scrolled out of view.
        if (m_Selected == 0) m_List.scrollOffset = Vector2.zero;
        else if (current is not null) m_List.ScrollTo(current.Element);

        var titles = current is null ? [] : ActionTitles(current);
        m_Primary.text = titles.Count > 0 ? titles[0] : "";

        m_Actions.Clear();
        var showActions = m_ActionsOpen && titles.Count > 0;
        m_Actions.EnableInClassList("palette__actions--open", showActions);
        // The window is only as tall as its list, so the list makes room for the actions shown over it.
        m_ListMinHeight = showActions ? titles.Count * ActionRowHeight + 16.0f : 0.0f;
        m_List.style.minHeight = m_ListMinHeight;
        FitHeight();
        if (!showActions) return;

        m_SelectedAction = Mathf.Clamp(m_SelectedAction, 0, titles.Count - 1);
        for (var i = 0; i < titles.Count; i++) {
            var index = i;
            var row = new VisualElement();
            row.AddToClassList("palette__row");
            row.AddToClassList("palette__action");
            row.EnableInClassList("palette--selected", i == m_SelectedAction);
            row.Add(new Label(titles[i]));
            var spacer = new VisualElement();
            spacer.AddToClassList("palette__spacer");
            row.Add(spacer);
            if (i == 0) row.Add(Key("↵"));
            if (i == 1) {
                row.Add(Key(s_ModifierKey));
                row.Add(Key("↵"));
            }

            row.RegisterCallback<ClickEvent>(_ => Run(index));
            m_Actions.Add(row);
        }
    }

    private void Run(int actionIndex) {
        if (Current is not { } current) return;

        m_ActionsOpen = false;

        if (current.Value is { } value) {
            Copy(actionIndex == 0 || actionIndex > value.Forms.Count ? value.Answer : value.Forms[actionIndex - 1].Text);
            return;
        }

        var item = current.Item!;
        if (item.Page is { } page) {
            Palette.Recency.Touch(item.Id);
            m_Page = page;
            m_Selected = 0;
            // Setting the same value raises no change event, so rebuild either way.
            m_Field.SetValueWithoutNotify("");
            Rebuild();
            FocusFieldSoon();
            return;
        }

        if (item.Actions.Count == 0) return;

        var action = item.Actions[Mathf.Clamp(actionIndex, 0, item.Actions.Count - 1)];
        if (action.CopyText is { } text) {
            Copy(text);
            return;
        }

        Palette.Recency.Touch(item.Id);
        if (action.KeepOpen) {
            Invoke(action);
            Rebuild();
            return;
        }

        // Run once the popup is gone: a command that opens a window or changes the selection while this window is
        // being destroyed mid-event makes other editor windows process events without a current view, which crashed
        // the hierarchy's tree view.
        Close();
        EditorApplication.delayCall += () => Invoke(action);
    }

    private static void Invoke(PaletteAction action) {
        try {
            action.Run();
        } catch (Exception ex) {
            Debug.LogException(ex);
        }
    }

    private void Copy(string text) {
        EditorGUIUtility.systemCopyBuffer = text;
        Close();
    }

    // --- Keyboard ---

    private void OnKeyDown(KeyDownEvent evt) {
        // Typing a character raises a second event without a key code; only the first is a key press.
        if (evt.keyCode == KeyCode.None) return;

        var handled = true;
        switch (evt.keyCode) {
            case KeyCode.DownArrow:
                Move(1);
                break;
            case KeyCode.UpArrow:
                Move(-1);
                break;
            case KeyCode.Return or KeyCode.KeypadEnter:
                Run(m_ActionsOpen ? m_SelectedAction : evt.ctrlKey || evt.commandKey ? 1 : 0);
                break;
            case KeyCode.K when evt.ctrlKey || evt.commandKey:
                m_ActionsOpen = !m_ActionsOpen;
                m_SelectedAction = 0;
                RefreshSelection();
                break;
            case KeyCode.Escape:
                Back();
                break;
            case KeyCode.Backspace when m_Page is not null && m_Field.value.Length == 0:
                LeavePage();
                break;
            default:
                handled = false;
                break;
        }

        if (!handled) return;

        evt.StopImmediatePropagation();
        rootVisualElement.focusController?.IgnoreEvent(evt);
    }

    private void Move(int delta) {
        if (m_ActionsOpen && Current is { } current) {
            var count = ActionTitles(current).Count;
            m_SelectedAction = (m_SelectedAction + delta + count) % count;
        } else if (m_Selectables.Count > 0) {
            m_Selected = (m_Selected + delta + m_Selectables.Count) % m_Selectables.Count;
        }

        RefreshSelection();
    }

    /// <summary>Escape undoes one thing at a time: the actions list, the typed text, the page, then the window.</summary>
    private void Back() {
        if (m_ActionsOpen) {
            m_ActionsOpen = false;
            RefreshSelection();
        } else if (m_Field.value.Length > 0) {
            m_Field.value = "";
        } else if (m_Page is not null) {
            LeavePage();
        } else {
            Close();
        }
    }

    private void LeavePage() {
        m_Page = null;
        m_Selected = 0;
        Rebuild();
        FocusFieldSoon();
    }

    // --- Size ---

    /// <summary>
    /// Make the window as tall as its content, up to the list's maximum. Called when the results or the actions list
    /// change, which is while handling input, so the window has its new size before it is next drawn.
    /// </summary>
    private void FitHeight() {
        var list = Mathf.Clamp(m_ContentHeight, m_ListMinHeight, ListMaxHeight);
        var border = rootVisualElement.ClassListContains("palette--square") ? 2.0f : 0.0f;
        var height = Mathf.Ceil(HeadHeight + list + FootHeight + border);
        if (Mathf.Abs(position.height - height) > 0.5f) position = PlaceInMainWindow(height);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_BingoMod;

/// <summary>
/// In-game settings popup rendered on a Unity Canvas.
/// Opens when the mod first runs or when the user presses the settings key.
/// All values persist to fh_bingo_mod_settings.json.
///
/// Custom-drawn controls (Image + Text + LayoutElement) instead of Unity's Dropdown/InputField/Toggle/Button,
/// because those built-in controls require prefab templates that are impractical to build
/// from code in IL2CPP. All click handling goes through RegisterClickable + RaycastAll.
/// </summary>
public class SettingsUI
{
    private GameObject _root;
    private Canvas _canvas;
    private bool _visible = false;

    private BingoMod _mod;
    private ModSettings _settings = new ModSettings();

    private Font _font;

    // Control state (custom-drawn, not Unity UI controls)
    private int _scopeIdx;
    private int _sizeIdx;
    private int _keyIdx;
    private bool _includeSizes;
    private bool _preferLatin;
    private bool _autoMark;

    // Value text references for updating display when settings change
    private Text _scopeValueText = null;
    private Text _sizeValueText = null;
    private Text _keyValueText = null;

    // Currently open dropdown popup (if any)
    private GameObject _openDropdown = null;

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

    public SettingsUI(BingoMod mod, ModSettings settings)
    {
        _mod = mod;
        _settings = settings;
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _root = new GameObject("FH_Bingo_Settings");
        _root.AddComponent<RectTransform>();
        UnityEngine.Object.DontDestroyOnLoad(_root);
        try
        {
            CreateRoot();
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError("[FH_BingoMod] SettingsUI.CreateRoot failed: " + ex);
            throw;
        }
    }

    public void ToggleVisible()
    {
        _visible = !_visible;
        if (_root != null) _root.SetActive(_visible);
        if (_visible) SyncFromSettings();
    }

    public bool IsVisible => _visible;

    public void DestroyRoot()
    {
        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }
    }

    /// <summary>
    /// Poll for mouse clicks via EventSystem raycast and dispatch to registered GameObject/Action pairs.
    /// Called from BingoMod.OnUpdate each frame.
    /// </summary>
    public void CheckClicks()
    {
        if (!Input.GetMouseButtonDown(0)) return;
        if (EventSystem.current == null) return;

        var pointerData = new PointerEventData(EventSystem.current);
        pointerData.position = Input.mousePosition;
        var results = new Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        EventSystem.current.RaycastAll(pointerData, results);

        var hitClickable = false;
        foreach (var result in results)
        {
            // Walk up the hierarchy — RaycastResult may hit a child (e.g. Text inside a dropdown),
            // not the parent GameObject we registered
            var go = result.gameObject;
            while (go != null)
            {
                foreach (var pair in _clickables.ToList())
                {
                    if (go == pair.go)
                    {
                        pair.onClick?.Invoke();
                        hitClickable = true;
                        return;
                    }
                }
                go = go.transform.parent?.gameObject;
            }
        }

        // If we clicked outside any clickable, close the open dropdown
        if (!hitClickable && _openDropdown != null)
        {
            CloseDropdown();
        }
    }

    public void RegisterClickable(GameObject go, Action onClick)
    {
        _clickables.Add((go, onClick));
    }

    /// <summary>
    /// Close any open dropdown popup.
    /// </summary>
    private void CloseDropdown()
    {
        if (_openDropdown != null)
        {
            UnityEngine.Object.Destroy(_openDropdown);
            _openDropdown = null;
        }
    }

    private void SyncFromSettings()
    {
        _scopeIdx = (int)_settings.ScopeKind;
        _sizeIdx = Array.IndexOf(new[] { 3, 4, 5, 6, 7 }, _settings.Size);
        if (_sizeIdx < 0) _sizeIdx = 2;
        var keyOptions = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        _keyIdx = Array.IndexOf(keyOptions, _settings.ToggleKey.ToString());
        if (_keyIdx < 0) _keyIdx = 0;
        _includeSizes = _settings.IncludeSizes;
        _preferLatin = _settings.PreferLatin;
        _autoMark = _settings.AutoMarkEnabled;

        if (_scopeValueText != null)
            _scopeValueText.text = new[] { "All maps (Global)", "Single map", "Multiple maps" }[Mathf.Clamp(_scopeIdx, 0, 2)];
        if (_sizeValueText != null)
            _sizeValueText.text = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" }[Mathf.Clamp(_sizeIdx, 0, 4)];
        if (_keyValueText != null)
            _keyValueText.text = keyOptions[Mathf.Clamp(_keyIdx, 0, 11)];
    }

    private void SyncToSettings()
    {
        var scopeOptions = new CardScope[] { CardScope.Global, CardScope.Map, CardScope.MultiMap };
        _settings.ScopeKind = scopeOptions[Mathf.Clamp(_scopeIdx, 0, scopeOptions.Length - 1)];

        var sizes = new[] { 3, 4, 5, 6, 7 };
        _settings.Size = sizes[Mathf.Clamp(_sizeIdx, 0, sizes.Length - 1)];

        var keyOptions = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        _settings.ToggleKey = (KeyCode)Enum.Parse(typeof(KeyCode), keyOptions[Mathf.Clamp(_keyIdx, 0, keyOptions.Length - 1)]);

        _settings.IncludeSizes = _includeSizes;
        _settings.PreferLatin = _preferLatin;
        _settings.AutoMarkEnabled = _autoMark;

        _mod.SaveSettings();
        _mod.RebuildCard();
    }

    private void CreateRoot()
    {
        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 200; // above the bingo card

        var raycaster = _root.AddComponent<GraphicRaycaster>();

        // Dim background
        var bg = NewUI("Background", _root.transform);
        var bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0, 0, 0, 0.6f);
        SetRect(bg, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // Panel
        var panel = NewUI("Panel", _root.transform);
        var panelImg = panel.AddComponent<Image>();
        panelImg.color = new Color(0.1f, 0.13f, 0.16f, 0.98f);
        SetRect(panel, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero, sizeDelta: new Vector2(520, 720));

        var layout = NewUI("Layout", panel.transform);
        var vl = layout.AddComponent<VerticalLayoutGroup>();
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(30, 30, 30, 30);
        vl.spacing = 12;
        SetRect(layout, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // Title
        var titleGo = NewUI("Title", layout.transform);
        var titleTxt = titleGo.AddComponent<Text>();
        titleTxt.text = "FH_BingoMod Settings";
        titleTxt.font = _font;
        titleTxt.fontSize = 22;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        SetRect(titleGo, sizeDelta: new Vector2(460, 40));

        // Version note
        var verGo = NewUI("Version", layout.transform);
        var verTxt = verGo.AddComponent<Text>();
        verTxt.text = "v1.0.0";
        verTxt.font = _font;
        verTxt.fontSize = 12;
        verTxt.alignment = TextAnchor.MiddleCenter;
        verTxt.color = new Color(0.5f, 0.55f, 0.6f);
        SetRect(verGo, sizeDelta: new Vector2(460, 20));

        void AddField(string labelText, GameObject control)
        {
            var row = NewUI("Row", layout.transform);
            var rl = row.AddComponent<HorizontalLayoutGroup>();
            rl.childAlignment = TextAnchor.MiddleLeft;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = false;
            rl.spacing = 12;
            SetRect(row, sizeDelta: new Vector2(460, 44));

            var labGo = NewUI("Label", row.transform);
            var labTxt = labGo.AddComponent<Text>();
            labTxt.text = labelText;
            labTxt.font = _font;
            labTxt.fontSize = 14;
            labTxt.alignment = TextAnchor.MiddleLeft;
            labTxt.color = new Color(0.8f, 0.85f, 0.9f);
            SetRect(labGo, sizeDelta: new Vector2(160, 32));

            control.transform.SetParent(row.transform, false);
        }

        // Scope dropdown (custom with popup)
        var scopeOptions = new[] { "All maps (Global)", "Single map", "Multiple maps" };
        var scopeCtrl = MakeDropdownPopup(scopeOptions, _scopeIdx, out _scopeValueText,
            (idx) => { _scopeIdx = idx; _scopeValueText.text = scopeOptions[idx];
                _mod.LoggerInstance.Msg("[FH_BingoMod] Scope set to: " + scopeOptions[idx]); CloseDropdown(); });
        AddField("Scope:", scopeCtrl);

        // Card size dropdown (custom with popup)
        var sizeOptions = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" };
        var sizeCtrl = MakeDropdownPopup(sizeOptions, _sizeIdx, out _sizeValueText,
            (idx) => { _sizeIdx = idx; _sizeValueText.text = sizeOptions[idx];
                _mod.LoggerInstance.Msg("[FH_BingoMod] Card size set to: " + sizeOptions[idx]); CloseDropdown(); });
        AddField("Card size:", sizeCtrl);

        // Toggle key dropdown (custom with popup)
        var keyOptions = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        var keyCtrl = MakeDropdownPopup(keyOptions, _keyIdx, out _keyValueText,
            (idx) => { _keyIdx = idx; _keyValueText.text = keyOptions[idx];
                _mod.LoggerInstance.Msg("[FH_BingoMod] Toggle key set to: " + keyOptions[idx]); CloseDropdown(); });
        AddField("Toggle key:", keyCtrl);

        // Drafts folder path (read-only display)
        var draftsCtrl = MakeTextDisplay(_settings.DraftsFolderPath);
        AddField("Drafts folder:", draftsCtrl);
        var draftsNote = NewUI("DraftsNote", layout.transform);
        var draftsNoteTxt = draftsNote.AddComponent<Text>();
        draftsNoteTxt.text = "Edit fh_bingo_mod_settings.json to change the drafts folder path.";
        draftsNoteTxt.font = _font;
        draftsNoteTxt.fontSize = 10;
        draftsNoteTxt.alignment = TextAnchor.MiddleLeft;
        draftsNoteTxt.color = new Color(0.5f, 0.55f, 0.6f);
        SetRect(draftsNote, sizeDelta: new Vector2(460, 20));

        // Checkboxes (custom toggles)
        var incSizesRow = MakeToggleCtrl("Include fish sizes (Tiny–Trophy)", _includeSizes,
            () => { _includeSizes = !_includeSizes;
                _mod.LoggerInstance.Msg("[FH_BingoMod] Include fish sizes: " + _includeSizes); });
        AddField("", incSizesRow);

        var prefLatinRow = MakeToggleCtrl("Show Latin names", _preferLatin,
            () => { _preferLatin = !_preferLatin;
                _mod.LoggerInstance.Msg("[FH_BingoMod] Show Latin names: " + _preferLatin); });
        AddField("", prefLatinRow);

        var autoMarkRow = MakeToggleCtrl("Auto-mark from FisherHUB drafts", _autoMark,
            () => { _autoMark = !_autoMark;
                _mod.LoggerInstance.Msg("[FH_BingoMod] Auto-mark drafts: " + _autoMark); });
        AddField("", autoMarkRow);

        // Spacer
        var spacer = NewUI("Spacer", layout.transform);
        SetRect(spacer, sizeDelta: new Vector2(460, 20));

        // Buttons — custom drawn
        var btnRow = NewUI("ButtonRow", layout.transform);
        var brl = btnRow.AddComponent<HorizontalLayoutGroup>();
        brl.childAlignment = TextAnchor.MiddleCenter;
        brl.childForceExpandWidth = true;
        brl.childForceExpandHeight = false;
        brl.spacing = 16;
        SetRect(btnRow, sizeDelta: new Vector2(460, 40));

        var saveBtn = MakeButton("Save", () =>
        {
            SyncToSettings();
            _mod.LoggerInstance.Msg("[FH_BingoMod] Settings saved.");
            SetVisible(false);
        });
        saveBtn.transform.SetParent(btnRow.transform, false);

        var cancelBtn = MakeButton("Cancel", () =>
        {
            _mod.LoggerInstance.Msg("[FH_BingoMod] Settings cancelled.");
            SetVisible(false);
        });
        cancelBtn.transform.SetParent(btnRow.transform, false);
    }

    /// <summary>Create a UI GameObject with a RectTransform and optional parent.</summary>
    private static GameObject NewUI(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        go.AddComponent<RectTransform>();
        if (parent != null)
            go.transform.SetParent(parent, false);
        return go;
    }

    /// <summary>Set common RectTransform properties (only those provided).</summary>
    private static void SetRect(GameObject go,
        Vector2? anchorMin = null, Vector2? anchorMax = null,
        Vector2? anchoredPos = null, Vector2? sizeDelta = null,
        Vector2? offsetMin = null, Vector2? offsetMax = null)
    {
        var rt = go.GetComponent<RectTransform>();
        if (anchorMin.HasValue) rt.anchorMin = anchorMin.Value;
        if (anchorMax.HasValue) rt.anchorMax = anchorMax.Value;
        if (anchoredPos.HasValue) rt.anchoredPosition = anchoredPos.Value;
        if (sizeDelta.HasValue) rt.sizeDelta = sizeDelta.Value;
        if (offsetMin.HasValue) rt.offsetMin = offsetMin.Value;
        if (offsetMax.HasValue) rt.offsetMax = offsetMax.Value;
    }

    /// <summary>
    /// Custom dropdown: Image background + Text value. Click cycles through options.
    /// Returns the control GameObject (already registered as clickable) and sets out valueText.
    /// </summary>
    /// <summary>
    /// Custom read-only text display: Image background + Text value.
    /// </summary>
    private GameObject MakeTextDisplay(string text)
    {
        var go = NewUI("TextDisplay");
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.18f, 0.21f, 0.25f, 1f);

        var txtGo = NewUI("Text", go.transform);
        var txt = txtGo.AddComponent<Text>();
        txt.text = text;
        txt.font = _font;
        txt.fontSize = 12;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = new Color(0.8f, 0.85f, 0.9f);
        SetRect(txtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

        SetRect(go, sizeDelta: new Vector2(280, 32));

        var le = go.AddComponent<LayoutElement>();
        le.minWidth = 280;
        le.minHeight = 32;
        le.preferredWidth = 280;
        le.preferredHeight = 32;

        return go;
    }

    /// <summary>
    /// Custom toggle: Image background + checkmark Text + label Text.
    /// Click flips state. Returns row GameObject.
    /// </summary>
    private GameObject MakeToggleCtrl(string label, bool isOn, Action onClick)
    {
        var row = NewUI("ToggleRow");
        var rl = row.AddComponent<HorizontalLayoutGroup>();
        rl.childAlignment = TextAnchor.MiddleLeft;
        rl.childForceExpandWidth = true;
        rl.childForceExpandHeight = false;
        rl.spacing = 8;
        SetRect(row, sizeDelta: new Vector2(280, 32));

        var bgGo = NewUI("Bg", row.transform);
        var bgImg = bgGo.AddComponent<Image>();
        bgImg.color = isOn ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        SetRect(bgGo, sizeDelta: new Vector2(24, 24));

        var leBg = bgGo.AddComponent<LayoutElement>();
        leBg.minWidth = 24;
        leBg.minHeight = 24;
        leBg.preferredWidth = 24;
        leBg.preferredHeight = 24;

        var checkGo = NewUI("Check", bgGo.transform);
        var checkTxt = checkGo.AddComponent<Text>();
        checkTxt.text = isOn ? "✓" : "✗";
        checkTxt.font = _font;
        checkTxt.fontSize = 14;
        checkTxt.alignment = TextAnchor.MiddleCenter;
        checkTxt.color = Color.white;
        SetRect(checkGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        var labelGo = NewUI("Label", row.transform);
        var txt = labelGo.AddComponent<Text>();
        txt.text = label;
        txt.font = _font;
        txt.fontSize = 13;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        SetRect(labelGo, sizeDelta: new Vector2(220, 32));

        RegisterClickable(bgGo, onClick);
        RegisterClickable(labelGo, onClick);
        return row;
    }

    /// <summary>
    /// Custom button: Image background + centered Text.
    /// </summary>
    private GameObject MakeButton(string text, Action onClick)
    {
        var go = NewUI("Button");
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.45f, 0.8f, 1f);

        var txtGo = NewUI("Text", go.transform);
        var txt = txtGo.AddComponent<Text>();
        txt.text = text;
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        SetRect(txtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        SetRect(go, sizeDelta: new Vector2(140, 32));

        var le = go.AddComponent<LayoutElement>();
        le.minWidth = 140;
        le.minHeight = 32;
        le.preferredWidth = 140;
        le.preferredHeight = 32;

        RegisterClickable(go, onClick);
        return go;
    }

    /// <summary>
    /// Custom dropdown with popup list of options.
    /// Click button to open popup, click option to select.
    /// </summary>
    private GameObject MakeDropdownPopup(string[] options, int selectedIndex, out Text valueText, Action<int> onSelect)
    {
        var container = NewUI("DropdownContainer");
        var containerVl = container.AddComponent<VerticalLayoutGroup>();
        containerVl.childAlignment = TextAnchor.MiddleLeft;
        containerVl.childForceExpandWidth = true;
        containerVl.childForceExpandHeight = false;
        containerVl.spacing = 2;
        var containerRt = container.GetComponent<RectTransform>();
        containerRt.sizeDelta = new Vector2(280, 32);

        // Button showing current value
        var btn = NewUI("Button", container.transform);
        var btnBg = btn.AddComponent<Image>();
        btnBg.color = new Color(0.18f, 0.21f, 0.25f, 1f);

        var txtGo = NewUI("Text", btn.transform);
        var txt = txtGo.AddComponent<Text>();
        txt.text = options[Mathf.Clamp(selectedIndex, 0, options.Length - 1)];
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        SetRect(txtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

        SetRect(btn, sizeDelta: new Vector2(280, 32));
        var btnLe = btn.AddComponent<LayoutElement>();
        btnLe.minWidth = 280; btnLe.minHeight = 32;
        btnLe.preferredWidth = 280; btnLe.preferredHeight = 32;

        // Popup panel with options (hidden by default)
        var popup = NewUI("Popup", container.transform);
        var popupBg = popup.AddComponent<Image>();
        popupBg.color = new Color(0.15f, 0.18f, 0.22f, 1f);
        var popupVl = popup.AddComponent<VerticalLayoutGroup>();
        popupVl.childAlignment = TextAnchor.MiddleLeft;
        popupVl.childForceExpandWidth = true;
        popupVl.childForceExpandHeight = false;
        popupVl.spacing = 0;
        popupVl.padding = new RectOffset(0, 0, 2, 2);
        SetRect(popup, sizeDelta: new Vector2(280, 0));
        popup.SetActive(false);

        // Option buttons
        for (int i = 0; i < options.Length; i++)
        {
            int optIdx = i;
            var optGo = NewUI("Option", popup.transform);
            var optBg = optGo.AddComponent<Image>();
            optBg.color = (i == selectedIndex) ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.18f, 0.21f, 0.25f, 1f);

            var optTxtGo = NewUI("Text", optGo.transform);
            var optTxt = optTxtGo.AddComponent<Text>();
            optTxt.text = options[i];
            optTxt.font = _font;
            optTxt.fontSize = 14;
            optTxt.alignment = TextAnchor.MiddleLeft;
            optTxt.color = Color.white;
            SetRect(optTxtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

            SetRect(optGo, sizeDelta: new Vector2(280, 28));
            var optLe = optGo.AddComponent<LayoutElement>();
            optLe.minWidth = 280; optLe.minHeight = 28;
            optLe.preferredWidth = 280; optLe.preferredHeight = 28;

            RegisterClickable(optGo, () => {
                txt.text = options[optIdx];
                valueText.text = options[optIdx];
                onSelect(optIdx);
                popup.SetActive(false);
                _openDropdown = null;
            });
        }

        // Button click toggles popup
        RegisterClickable(btn, () => {
            var isOpen = !popup.activeSelf;
            popup.SetActive(isOpen);
            _openDropdown = isOpen ? popup : null;
        });

        valueText = txt;
        return container;
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_root != null) _root.SetActive(_visible);
    }
}

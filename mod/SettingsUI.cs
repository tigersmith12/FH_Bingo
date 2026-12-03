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
/// Custom-drawn controls (Image + Text) instead of Unity's Dropdown/InputField/Toggle/Button,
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

    // Font shared by all text
    private Font _font;

    // Control state (custom-drawn, not Unity UI controls)
    private int _scopeIdx;
    private int _sizeIdx;
    private int _keyIdx;
    private bool _includeSizes;
    private bool _preferLatin;
    private bool _autoMark;

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

    // Control references for value syncing
    private Text _scopeValueText = null;
    private Text _sizeValueText = null;
    private Text _keyValueText = null;
    private Text _draftsPathText = null;
    private Text _includeSizesText = null;
    private Text _preferLatinText = null;
    private Text _autoMarkText = null;
    private GameObject _includeSizesBg = null;
    private GameObject _preferLatinBg = null;
    private GameObject _autoMarkBg = null;

    public SettingsUI(BingoMod mod, ModSettings settings)
    {
        _mod = mod;
        _settings = settings;
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _root = new GameObject("FH_Bingo_Settings");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        CreateRoot();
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

        foreach (var result in results)
        {
            foreach (var pair in _clickables.ToList())
            {
                if (result.gameObject == pair.go)
                {
                    pair.onClick?.Invoke();
                    return;
                }
            }
        }
    }

    public void RegisterClickable(GameObject go, Action onClick)
    {
        _clickables.Add((go, onClick));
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

        RefreshControlText();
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

    private void RefreshControlText()
    {
        if (_scopeValueText != null)
            _scopeValueText.text = new[] { "All maps (Global)", "Single map", "Multiple maps" }[Mathf.Clamp(_scopeIdx, 0, 2)];
        if (_sizeValueText != null)
            _sizeValueText.text = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" }[Mathf.Clamp(_sizeIdx, 0, 4)];
        if (_keyValueText != null)
            _keyValueText.text = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" }[Mathf.Clamp(_keyIdx, 0, 11)];
        if (_draftsPathText != null)
            _draftsPathText.text = _settings.DraftsFolderPath;
        if (_includeSizesText != null)
            _includeSizesText.text = "Include fish sizes (Tiny–Trophy)";
        if (_preferLatinText != null)
            _preferLatinText.text = "Show Latin names";
        if (_autoMarkText != null)
            _autoMarkText.text = "Auto-mark from FisherHUB drafts";

        if (_includeSizesBg != null)
        {
            var img = _includeSizesBg.GetComponent<Image>();
            img.color = _includeSizes ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        }
        if (_preferLatinBg != null)
        {
            var img = _preferLatinBg.GetComponent<Image>();
            img.color = _preferLatin ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        }
        if (_autoMarkBg != null)
        {
            var img = _autoMarkBg.GetComponent<Image>();
            img.color = _autoMark ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        }
    }

    private void CreateRoot()
    {
        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 200; // above the bingo card

        var raycaster = _root.AddComponent<GraphicRaycaster>();

        // Dim background
        var bg = new GameObject("Background");
        bg.transform.SetParent(_root.transform, false);
        var bgImg = bg.AddComponent<Image>();
        bgImg.color = new Color(0, 0, 0, 0.6f);
        var brt = bg.GetComponent<RectTransform>();
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;

        // Panel
        var panel = new GameObject("Panel");
        panel.transform.SetParent(_root.transform, false);
        var panelImg = panel.AddComponent<Image>();
        panelImg.color = new Color(0.1f, 0.13f, 0.16f, 0.95f);
        var prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.5f, 0.5f);
        prt.anchorMax = new Vector2(0.5f, 0.5f);
        prt.anchoredPosition = Vector2.zero;
        prt.sizeDelta = new Vector2(520, 700);

        var layout = new GameObject("Layout");
        layout.transform.SetParent(panel.transform, false);
        var vl = layout.AddComponent<VerticalLayoutGroup>();
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(30, 30, 30, 30);
        vl.spacing = 14;
        var lrt = layout.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        // Title
        var titleGo = new GameObject("Title");
        titleGo.transform.SetParent(layout.transform, false);
        var titleTxt = titleGo.AddComponent<Text>();
        titleTxt.text = "FH_BingoMod Settings";
        titleTxt.font = _font;
        titleTxt.fontSize = 22;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        var trt = titleGo.GetComponent<RectTransform>();
        trt.sizeDelta = new Vector2(460, 40);

        // Version note
        var verGo = new GameObject("Version");
        verGo.transform.SetParent(layout.transform, false);
        var verTxt = verGo.AddComponent<Text>();
        verTxt.text = "v1.0.0";
        verTxt.font = _font;
        verTxt.fontSize = 12;
        verTxt.alignment = TextAnchor.MiddleCenter;
        verTxt.color = new Color(0.5f, 0.55f, 0.6f);
        var vrt = verGo.GetComponent<RectTransform>();
        vrt.sizeDelta = new Vector2(460, 20);

        void AddField(string labelText, GameObject control)
        {
            var row = new GameObject("Row");
            row.transform.SetParent(layout.transform, false);
            var rl = row.AddComponent<HorizontalLayoutGroup>();
            rl.childAlignment = TextAnchor.MiddleLeft;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = false;
            rl.spacing = 12;
            var rrt = row.GetComponent<RectTransform>();
            rrt.sizeDelta = new Vector2(460, 44);

            var labGo = new GameObject("Label");
            labGo.transform.SetParent(row.transform, false);
            var labTxt = labGo.AddComponent<Text>();
            labTxt.text = labelText;
            labTxt.font = _font;
            labTxt.fontSize = 14;
            labTxt.alignment = TextAnchor.MiddleLeft;
            labTxt.color = new Color(0.8f, 0.85f, 0.9f);
            var lrt2 = labGo.GetComponent<RectTransform>();
            lrt2.sizeDelta = new Vector2(160, 32);

            control.transform.SetParent(row.transform, false);
        }

        // Scope dropdown (custom)
        _scopeValueText = null;
        var scopeCtrl = MakeDropdownCtrl(new[] { "All maps (Global)", "Single map", "Multiple maps" },
            _scopeIdx, out _scopeValueText,
            () => { _scopeIdx = (_scopeIdx + 1) % 3; RefreshControlText(); });
        AddField("Scope:", scopeCtrl);

        // Card size dropdown (custom)
        _sizeValueText = null;
        var sizeCtrl = MakeDropdownCtrl(new[] { "3×3", "4×4", "5×5", "6×6", "7×7" },
            _sizeIdx, out _sizeValueText,
            () => { _sizeIdx = (_sizeIdx + 1) % 5; RefreshControlText(); });
        AddField("Card size:", sizeCtrl);

        // Toggle key dropdown (custom)
        var keyOptions = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        _keyValueText = null;
        var keyCtrl = MakeDropdownCtrl(keyOptions, _keyIdx, out _keyValueText,
            () => { _keyIdx = (_keyIdx + 1) % 12; RefreshControlText(); });
        AddField("Toggle key:", keyCtrl);

        // Drafts folder path input (custom - display only, editable via JSON)
        var draftsCtrl = MakeTextDisplay(_settings.DraftsFolderPath, out _draftsPathText);
        AddField("Drafts folder:", draftsCtrl);
        var draftsNote = new GameObject("DraftsNote");
        draftsNote.transform.SetParent(layout.transform, false);
        var draftsNoteTxt = draftsNote.AddComponent<Text>();
        draftsNoteTxt.text = "Edit fh_bingo_mod_settings.json to change the drafts folder path.";
        draftsNoteTxt.font = _font;
        draftsNoteTxt.fontSize = 10;
        draftsNoteTxt.alignment = TextAnchor.MiddleLeft;
        draftsNoteTxt.color = new Color(0.5f, 0.55f, 0.6f);
        var dnrt = draftsNote.GetComponent<RectTransform>();
        dnrt.sizeDelta = new Vector2(460, 20);

        // Checkboxes (custom toggles)
        _includeSizesBg = null;
        var incSizesRow = MakeToggleCtrl("Include fish sizes (Tiny–Trophy)", _includeSizes, out _includeSizesText, out _includeSizesBg,
            () => { _includeSizes = !_includeSizes; RefreshControlText(); });
        AddField("", incSizesRow);

        _preferLatinBg = null;
        var prefLatinRow = MakeToggleCtrl("Show Latin names", _preferLatin, out _preferLatinText, out _preferLatinBg,
            () => { _preferLatin = !_preferLatin; RefreshControlText(); });
        AddField("", prefLatinRow);

        _autoMarkBg = null;
        var autoMarkRow = MakeToggleCtrl("Auto-mark from FisherHUB drafts", _autoMark, out _autoMarkText, out _autoMarkBg,
            () => { _autoMark = !_autoMark; RefreshControlText(); });
        AddField("", autoMarkRow);

        // Spacer
        var spacer = new GameObject("Spacer");
        spacer.transform.SetParent(layout.transform, false);
        var srt = spacer.GetComponent<RectTransform>();
        srt.sizeDelta = new Vector2(460, 20);

        // Buttons — custom drawn
        var btnRow = new GameObject("ButtonRow");
        btnRow.transform.SetParent(layout.transform, false);
        var brl = btnRow.AddComponent<HorizontalLayoutGroup>();
        brl.childAlignment = TextAnchor.MiddleCenter;
        brl.childForceExpandWidth = true;
        brl.childForceExpandHeight = false;
        brl.spacing = 16;
        var brrt = btnRow.GetComponent<RectTransform>();
        brrt.sizeDelta = new Vector2(460, 40);

        var saveBtn = MakeButton("Save", () => { SyncToSettings(); SetVisible(false); });
        saveBtn.transform.SetParent(btnRow.transform, false);
        RegisterClickable(saveBtn, () => { SyncToSettings(); SetVisible(false); });

        var cancelBtn = MakeButton("Cancel", () => SetVisible(false));
        cancelBtn.transform.SetParent(btnRow.transform, false);
        RegisterClickable(cancelBtn, () => SetVisible(false));
    }

    /// <summary>
    /// Custom dropdown: Image background + Text value. Click cycles through options.
    /// Returns the control GameObject and sets out valueText for later updates.
    /// </summary>
    private GameObject MakeDropdownCtrl(string[] options, int selectedIndex, out Text valueText, Action onClick)
    {
        var go = new GameObject("Dropdown");
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.23f, 0.26f, 1f);

        var txtGo = new GameObject("Text");
        txtGo.transform.SetParent(go.transform, false);
        var txt = txtGo.AddComponent<Text>();
        txt.text = options[Mathf.Clamp(selectedIndex, 0, options.Length - 1)];
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        var trt = txtGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8, 0);
        trt.offsetMax = new Vector2(-8, 0);

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 32);

        valueText = txt;
        return go;
    }

    /// <summary>
    /// Custom read-only text display: Image background + Text value.
    /// </summary>
    private GameObject MakeTextDisplay(string text, out Text valueText)
    {
        var go = new GameObject("TextDisplay");
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.23f, 0.26f, 1f);

        var txtGo = new GameObject("Text");
        txtGo.transform.SetParent(go.transform, false);
        var txt = txtGo.AddComponent<Text>();
        txt.text = text;
        txt.font = _font;
        txt.fontSize = 12;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = new Color(0.8f, 0.85f, 0.9f);
        var trt = txtGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(8, 0);
        trt.offsetMax = new Vector2(-8, 0);

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 32);

        valueText = txt;
        return go;
    }

    /// <summary>
    /// Custom toggle: Image background + checkmark Text + label Text.
    /// Click flips state. Returns row GameObject and sets out text/bg for updates.
    /// </summary>
    private GameObject MakeToggleCtrl(string label, bool isOn, out Text labelText, out GameObject bg, Action onClick)
    {
        var row = new GameObject("ToggleRow");
        var rl = row.AddComponent<HorizontalLayoutGroup>();
        rl.childAlignment = TextAnchor.MiddleLeft;
        rl.childForceExpandWidth = true;
        rl.childForceExpandHeight = false;
        rl.spacing = 8;
        var rrt = row.GetComponent<RectTransform>();
        rrt.sizeDelta = new Vector2(280, 32);

        var bgGo = new GameObject("Bg");
        bgGo.transform.SetParent(row.transform, false);
        var bgImg = bgGo.AddComponent<Image>();
        bgImg.color = isOn ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        var brt = bgGo.GetComponent<RectTransform>();
        brt.sizeDelta = new Vector2(24, 24);

        var checkGo = new GameObject("Check");
        checkGo.transform.SetParent(bgGo.transform, false);
        var checkTxt = checkGo.AddComponent<Text>();
        checkTxt.text = isOn ? "✓" : "✗";
        checkTxt.font = _font;
        checkTxt.fontSize = 14;
        checkTxt.alignment = TextAnchor.MiddleCenter;
        checkTxt.color = Color.white;
        var crt = checkGo.GetComponent<RectTransform>();
        crt.anchorMin = Vector2.zero;
        crt.anchorMax = Vector2.one;
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;

        var labelGo = new GameObject("Label");
        labelGo.transform.SetParent(row.transform, false);
        var txt = labelGo.AddComponent<Text>();
        txt.text = label;
        txt.font = _font;
        txt.fontSize = 13;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        var lrt = labelGo.GetComponent<RectTransform>();
        lrt.sizeDelta = new Vector2(220, 32);

        bg = bgGo;
        labelText = txt;
        RegisterClickable(bgGo, onClick);
        RegisterClickable(labelGo, onClick);
        return row;
    }

    /// <summary>
    /// Custom button: Image background + centered Text.
    /// </summary>
    private GameObject MakeButton(string text, Action onClick)
    {
        var go = new GameObject("Button");
        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.2f, 0.45f, 0.8f, 1f);

        var txtGo = new GameObject("Text");
        txtGo.transform.SetParent(go.transform, false);
        var txt = txtGo.AddComponent<Text>();
        txt.text = text;
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        var trt = txtGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(140, 32);

        RegisterClickable(go, onClick);
        return go;
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_root != null) _root.SetActive(_visible);
    }
}

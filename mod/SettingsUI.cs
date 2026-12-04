using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_BingoMod;

/// <summary>
/// In-game settings popup — opened from the cog wheel button in the top-right.
/// All values persist to fh_bingo_mod_settings.json.
/// </summary>
public class SettingsUI
{
    private GameObject _root;
    private Canvas _canvas;
    private bool _visible = false;

    private BingoMod _mod;
    private ModSettings _settings = new ModSettings();

    private Font _font;

    // Control state
    private int _scopeIdx;
    private int _sizeIdx;
    private int _languageIdx;
    private bool _includeLatin;
    private bool _hideImages;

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
        _root.AddComponent(Il2CppType.Of<RectTransform>());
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

        if (!hitClickable && _openDropdown != null)
        {
            CloseDropdown();
        }
    }

    public void RegisterClickable(GameObject go, Action onClick)
    {
        _clickables.Add((go, onClick));
    }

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
        var langOpts = new[] { "English", "Latin" };
        _languageIdx = _includeLatin ? 1 : 0;
        _includeLatin = _settings.PreferLatin;
        _hideImages = _settings.HideImages;

        if (_scopeValueText != null)
            _scopeValueText.text = new[] { "Single map", "Global (all maps)" }[Mathf.Clamp(_scopeIdx, 0, 1)];
        if (_sizeValueText != null)
            _sizeValueText.text = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" }[Mathf.Clamp(_sizeIdx, 0, 4)];
        if (_langValueText != null)
            _langValueText.text = langOpts[_languageIdx];
    }

    private void SyncToSettings()
    {
        var scopeOptions = new CardScope[] { CardScope.Map, CardScope.Global };
        _settings.ScopeKind = scopeOptions[Mathf.Clamp(_scopeIdx, 0, 1)];

        var sizes = new[] { 3, 4, 5, 6, 7 };
        _settings.Size = sizes[Mathf.Clamp(_sizeIdx, 0, sizes.Length - 1)];

        _settings.PreferLatin = _includeLatin;
        _settings.HideImages = _hideImages;

        _mod.SaveSettings();
        _mod.RebuildCard();
    }

    private void CreateRoot()
    {
        _canvas = _root.AddComponent(Il2CppType.Of<Canvas>()) as Canvas;
        if (_canvas == null) throw new System.NullReferenceException("Canvas component is null");
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 300;

        var raycaster = _root.AddComponent(Il2CppType.Of<GraphicRaycaster>()) as GraphicRaycaster;
        if (raycaster == null) throw new System.NullReferenceException("GraphicRaycaster component is null");

        // Dim background
        var bg = NewUI("Background", _root.transform);
        var bgImg = bg.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (bgImg == null) throw new System.NullReferenceException("Background Image component is null");
        bgImg.color = new Color(0, 0, 0, 0.6f);
        SetRect(bg, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // Panel — narrower than before since we removed drafts folder input
        var panel = NewUI("Panel", _root.transform);
        var panelImg = panel.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (panelImg == null) throw new System.NullReferenceException("Panel Image component is null");
        panelImg.color = new Color(0.1f, 0.13f, 0.16f, 0.98f);
        SetRect(panel, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero, sizeDelta: new Vector2(500, 560));

        var layout = NewUI("Layout", panel.transform);
        var vl = layout.AddComponent(Il2CppType.Of<VerticalLayoutGroup>()) as VerticalLayoutGroup;
        if (vl == null) throw new System.NullReferenceException("VerticalLayoutGroup component is null");
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(30, 30, 30, 30);
        vl.spacing = 12;
        SetRect(layout, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // Title
        var titleGo = NewUI("Title", layout.transform);
        var titleTxt = titleGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (titleTxt == null) throw new System.NullReferenceException("Title Text component is null");
        titleTxt.text = "FH_BingoMod Settings";
        titleTxt.font = _font;
        titleTxt.fontSize = 22;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        SetRect(titleGo, sizeDelta: new Vector2(440, 40));

        void AddField(string labelText, GameObject control)
        {
            var row = NewUI("Row", layout.transform);
            var rl = row.AddComponent(Il2CppType.Of<HorizontalLayoutGroup>()) as HorizontalLayoutGroup;
            if (rl == null) throw new System.NullReferenceException("HorizontalLayoutGroup component is null");
            rl.childAlignment = TextAnchor.MiddleLeft;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = false;
            rl.spacing = 12;
            SetRect(row, sizeDelta: new Vector2(440, 44));

            var labGo = NewUI("Label", row.transform);
            var labTxt = labGo.AddComponent(Il2CppType.Of<Text>()) as Text;
            if (labTxt == null) throw new System.NullReferenceException("Label Text component is null");
            labTxt.text = labelText;
            labTxt.font = _font;
            labTxt.fontSize = 14;
            labTxt.alignment = TextAnchor.MiddleLeft;
            labTxt.color = new Color(0.8f, 0.85f, 0.9f);
            SetRect(labGo, sizeDelta: new Vector2(150, 32));

            control.transform.SetParent(row.transform, false);
        }

        // Map selection dropdown (Single map vs Global)
        var mapOptions = new[] { "Single map", "Global (all maps)" };
        var mapCtrl = MakeDropdownPopup(mapOptions, _scopeIdx, out _scopeValueText,
            (idx) => { _scopeIdx = idx; _scopeValueText.text = mapOptions[idx];
                _mod.LoggerInstance.Msg("[FH_BingoMod] Map set to: " + mapOptions[idx]); CloseDropdown(); });
        AddField("Map:", mapCtrl);

        // Grid size dropdown
        var sizeOptions = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" };
        var sizeCtrl = MakeDropdownPopup(sizeOptions, _sizeIdx, out _sizeValueText,
            (idx) => { _sizeIdx = idx; _sizeValueText.text = sizeOptions[idx];
                _mod.LoggerInstance.Msg("[FH_BingoMod] Grid size set to: " + sizeOptions[idx]); CloseDropdown(); });
        AddField("Grid size:", sizeCtrl);

        // Language dropdown (English / Latin)
        var langOptions = new[] { "English", "Latin" };
        var langCtrl = MakeDropdownPopup(langOptions, _languageIdx, out _langValueText,
            (idx) => { _languageIdx = idx; _langValueText.text = langOptions[idx];
                _includeLatin = (idx == 1);
                _mod.LoggerInstance.Msg("[FH_BingoMod] Language set to: " + langOptions[idx]); CloseDropdown(); });
        AddField("Language:", langCtrl);

        // Toggle: Show Latin names
        var latinRow = MakeToggleCtrl("Show Latin names", _includeLatin,
            () => { _includeLatin = !_includeLatin;
                _mod.LoggerInstance.Msg("[FH_BingoMod] Latin names: " + _includeLatin); });
        AddField("", latinRow);

        // Toggle: Hide fish images
        var hideImagesRow = MakeToggleCtrl("Hide fish images", _hideImages,
            () => { _hideImages = !_hideImages;
                _mod.LoggerInstance.Msg("[FH_BingoMod] Hide fish images: " + _hideImages); });
        AddField("", hideImagesRow);

        // Spacer
        var spacer = NewUI("Spacer", layout.transform);
        SetRect(spacer, sizeDelta: new Vector2(440, 20));

        // Buttons — Save and New Card
        var btnRow = NewUI("ButtonRow", layout.transform);
        var brl = btnRow.AddComponent(Il2CppType.Of<HorizontalLayoutGroup>()) as HorizontalLayoutGroup;
        if (brl == null) throw new System.NullReferenceException("HorizontalLayoutGroup component is null");
        brl.childAlignment = TextAnchor.MiddleCenter;
        brl.childForceExpandWidth = true;
        brl.childForceExpandHeight = false;
        brl.spacing = 16;
        SetRect(btnRow, sizeDelta: new Vector2(440, 40));

        var saveBtn = MakeButton("Save", () =>
        {
            SyncToSettings();
            _mod.LoggerInstance.Msg("[FH_BingoMod] Settings saved.");
            SetVisible(false);
        });
        saveBtn.transform.SetParent(btnRow.transform, false);

        var newCardBtn = MakeButton("New card", () =>
        {
            _mod.RebuildCard();
            _mod.LoggerInstance.Msg("[FH_BingoMod] New card generated.");
            SetVisible(false);
        });
        newCardBtn.transform.SetParent(btnRow.transform, false);

        // Cog wheel button — always visible top-right, toggles settings panel
        var cogBtn = NewUI("CogButton", _root.transform);
        var cogImg = cogBtn.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (cogImg == null) throw new System.NullReferenceException("Cog button Image component is null");
        cogImg.color = new Color(0.2f, 0.45f, 0.8f, 1f);
        SetRect(cogBtn, anchorMin: new Vector2(1, 1), anchorMax: new Vector2(1, 1),
            anchoredPos: new Vector2(-20, -20), sizeDelta: new Vector2(40, 40));

        var cogTxtGo = NewUI("CogText", cogBtn.transform);
        var cogTxt = cogTxtGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (cogTxt == null) throw new System.NullReferenceException("Cog button Text component is null");
        cogTxt.text = "⚙";
        cogTxt.font = _font;
        cogTxt.fontSize = 24;
        cogTxt.alignment = TextAnchor.MiddleCenter;
        cogTxt.color = Color.white;
        SetRect(cogTxtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        RegisterClickable(cogBtn, () =>
        {
            ToggleVisible();
        });
    }

    private GameObject MakeDropdownPopup(string[] options, int selectedIndex, out Text valueText, Action<int> onSelect)
    {
        var container = NewUI("DropdownContainer");
        var containerVl = container.AddComponent(Il2CppType.Of<VerticalLayoutGroup>()) as VerticalLayoutGroup;
        if (containerVl == null) throw new System.NullReferenceException("VerticalLayoutGroup component is null");
        containerVl.childAlignment = TextAnchor.MiddleLeft;
        containerVl.childForceExpandWidth = true;
        containerVl.childForceExpandHeight = false;
        containerVl.spacing = 2;
        var containerRt = container.GetComponent<RectTransform>();
        containerRt.sizeDelta = new Vector2(280, 32);

        // Button showing current value
        var btn = NewUI("Button", container.transform);
        var btnBg = btn.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (btnBg == null) throw new System.NullReferenceException("Button Image component is null");
        btnBg.color = new Color(0.18f, 0.21f, 0.25f, 1f);

        var txtGo = NewUI("Text", btn.transform);
        var txt = txtGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (txt == null) throw new System.NullReferenceException("Text component is null");
        txt.text = options[Mathf.Clamp(selectedIndex, 0, options.Length - 1)];
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = Color.white;
        SetRect(txtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

        SetRect(btn, sizeDelta: new Vector2(280, 32));
        var btnLe = btn.AddComponent(Il2CppType.Of<LayoutElement>()) as LayoutElement;
        if (btnLe == null) throw new System.NullReferenceException("LayoutElement component is null");
        btnLe.minWidth = 280; btnLe.minHeight = 32;
        btnLe.preferredWidth = 280; btnLe.preferredHeight = 32;

        // Popup panel with options (hidden by default)
        var popup = NewUI("Popup", container.transform);
        var popupBg = popup.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (popupBg == null) throw new System.NullReferenceException("Popup Image component is null");
        popupBg.color = new Color(0.15f, 0.18f, 0.22f, 1f);
        var popupVl = popup.AddComponent(Il2CppType.Of<VerticalLayoutGroup>()) as VerticalLayoutGroup;
        if (popupVl == null) throw new System.NullReferenceException("Popup VerticalLayoutGroup component is null");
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
            var optBg = optGo.AddComponent(Il2CppType.Of<Image>()) as Image;
            if (optBg == null) throw new System.NullReferenceException("Option Image component is null");
            optBg.color = (i == selectedIndex) ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.18f, 0.21f, 0.25f, 1f);

            var optTxtGo = NewUI("Text", optGo.transform);
            var optTxt = optTxtGo.AddComponent(Il2CppType.Of<Text>()) as Text;
            if (optTxt == null) throw new System.NullReferenceException("Option Text component is null");
            optTxt.text = options[i];
            optTxt.font = _font;
            optTxt.fontSize = 14;
            optTxt.alignment = TextAnchor.MiddleLeft;
            optTxt.color = Color.white;
            SetRect(optTxtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

            SetRect(optGo, sizeDelta: new Vector2(280, 28));
            var optLe = optGo.AddComponent(Il2CppType.Of<LayoutElement>()) as LayoutElement;
            if (optLe == null) throw new System.NullReferenceException("Option LayoutElement component is null");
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

    private GameObject MakeToggleCtrl(string label, bool isOn, Action onClick)
    {
        var row = NewUI("ToggleRow");
        var rl = row.AddComponent(Il2CppType.Of<HorizontalLayoutGroup>()) as HorizontalLayoutGroup;
        if (rl == null) throw new System.NullReferenceException("HorizontalLayoutGroup component is null");
        rl.childAlignment = TextAnchor.MiddleLeft;
        rl.childForceExpandWidth = true;
        rl.childForceExpandHeight = false;
        rl.spacing = 8;
        SetRect(row, sizeDelta: new Vector2(280, 32));

        var bgGo = NewUI("Bg", row.transform);
        var bgImg = bgGo.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (bgImg == null) throw new System.NullReferenceException("Toggle Image component is null");
        bgImg.color = isOn ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
        SetRect(bgGo, sizeDelta: new Vector2(24, 24));

        var leBg = bgGo.AddComponent(Il2CppType.Of<LayoutElement>()) as LayoutElement;
        if (leBg == null) throw new System.NullReferenceException("Toggle LayoutElement component is null");
        leBg.minWidth = 24; leBg.minHeight = 24;
        leBg.preferredWidth = 24; leBg.preferredHeight = 24;

        var checkGo = NewUI("Check", bgGo.transform);
        var checkTxt = checkGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (checkTxt == null) throw new System.NullReferenceException("Toggle Check Text component is null");
        checkTxt.text = isOn ? "✓" : "✗";
        checkTxt.font = _font;
        checkTxt.fontSize = 14;
        checkTxt.alignment = TextAnchor.MiddleCenter;
        checkTxt.color = Color.white;
        SetRect(checkGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        var labelGo = NewUI("Label", row.transform);
        var txt = labelGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (txt == null) throw new System.NullReferenceException("Toggle Label Text component is null");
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

    private GameObject MakeButton(string text, Action onClick)
    {
        var go = NewUI("Button");
        var bg = go.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (bg == null) throw new System.NullReferenceException("Button Image component is null");
        bg.color = new Color(0.2f, 0.45f, 0.8f, 1f);

        var txtGo = NewUI("Text", go.transform);
        var txt = txtGo.AddComponent(Il2CppType.Of<Text>()) as Text;
        if (txt == null) throw new System.NullReferenceException("Button Text component is null");
        txt.text = text;
        txt.font = _font;
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        SetRect(txtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        SetRect(go, sizeDelta: new Vector2(140, 32));

        var le = go.AddComponent(Il2CppType.Of<LayoutElement>()) as LayoutElement;
        if (le == null) throw new System.NullReferenceException("Button LayoutElement component is null");
        le.minWidth = 140; le.minHeight = 32;
        le.preferredWidth = 140; le.preferredHeight = 32;

        RegisterClickable(go, onClick);
        return go;
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_root != null) _root.SetActive(_visible);
    }

    /// <summary>Create a UI GameObject with a RectTransform and optional parent.</summary>
    private static GameObject NewUI(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        go.AddComponent(Il2CppType.Of<RectTransform>());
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

    // Value text references for updating display when settings change
    private Text _scopeValueText = null;
    private Text _sizeValueText = null;
    private Text _langValueText = null;
}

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
/// </summary>
public class SettingsUI
{
    private GameObject _root;
    private Canvas _canvas;
    private bool _visible = false;

    private BingoMod _mod;
    private ModSettings _settings = new ModSettings();
    // UI fields
    private Dropdown _scopeDropdown = null;
    private Dropdown _sizeDropdown = null;
    private Dropdown _keyDropdown = null;
    private InputField _draftsPathInput = null;
    private Toggle _includeSizesToggle = null;
    private Toggle _preferLatinToggle = null;
    private Toggle _autoMarkToggle = null;

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

    public SettingsUI(BingoMod mod, ModSettings settings)
    {
        _mod = mod;
        _settings = settings;
        _root = new GameObject("FH_Bingo_Settings");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        CreateRoot();
    }

    public void ToggleVisible()
    {
        _visible = !_visible;
        if (_root != null) _root.SetActive(_visible);
        if (_visible) PopulateFields();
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

    private void PopulateFields()
    {
        if (_scopeDropdown != null)
            _scopeDropdown.value = (int)_settings.ScopeKind;
        if (_sizeDropdown != null)
        {
            var idx = Array.IndexOf(new[] { 3, 4, 5, 6, 7 }, _settings.Size);
            _sizeDropdown.value = idx < 0 ? 2 : idx;
        }
        if (_keyDropdown != null)
        {
            var keyName = _settings.ToggleKey.ToString();
            var opts = _keyDropdown.options;
            for (int i = 0; i < opts.Count; i++)
            {
                if (opts[i].text == keyName) { _keyDropdown.value = i; break; }
            }
        }
        if (_draftsPathInput != null)
            _draftsPathInput.text = _settings.DraftsFolderPath;
        if (_includeSizesToggle != null)
            _includeSizesToggle.isOn = _settings.IncludeSizes;
        if (_preferLatinToggle != null)
            _preferLatinToggle.isOn = _settings.PreferLatin;
        if (_autoMarkToggle != null)
            _autoMarkToggle.isOn = _settings.AutoMarkEnabled;
    }

    private void ApplyFields()
    {
        if (_scopeDropdown != null)
            _settings.ScopeKind = (CardScope)_scopeDropdown.value;
        if (_sizeDropdown != null)
            _settings.Size = new[] { 3, 4, 5, 6, 7 }[_sizeDropdown.value];
        if (_keyDropdown != null)
        {
            var keyName = _keyDropdown.options[_keyDropdown.value].text;
            _settings.ToggleKey = (KeyCode)Enum.Parse(typeof(KeyCode), keyName);
        }
        if (_draftsPathInput != null)
            _settings.DraftsFolderPath = _draftsPathInput.text;
        if (_includeSizesToggle != null)
            _settings.IncludeSizes = _includeSizesToggle.isOn;
        if (_preferLatinToggle != null)
            _settings.PreferLatin = _preferLatinToggle.isOn;
        if (_autoMarkToggle != null)
            _settings.AutoMarkEnabled = _autoMarkToggle.isOn;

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
        prt.sizeDelta = new Vector2(520, 640);

        var layout = new GameObject("Layout");
        layout.transform.SetParent(panel.transform, false);
        var vl = layout.AddComponent<VerticalLayoutGroup>();
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(30, 30, 30, 30);
        vl.spacing = 16;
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
        titleTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        titleTxt.fontSize = 22;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        var trt = titleGo.GetComponent<RectTransform>();
        trt.sizeDelta = new Vector2(460, 40);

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
            rrt.sizeDelta = new Vector2(460, 40);

            var labGo = new GameObject("Label");
            labGo.transform.SetParent(row.transform, false);
            var labTxt = labGo.AddComponent<Text>();
            labTxt.text = labelText;
            labTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labTxt.fontSize = 14;
            labTxt.alignment = TextAnchor.MiddleLeft;
            labTxt.color = new Color(0.8f, 0.85f, 0.9f);
            var lrt2 = labGo.GetComponent<RectTransform>();
            lrt2.sizeDelta = new Vector2(160, 30);

            control.transform.SetParent(row.transform, false);
        }

        // Scope dropdown
        _scopeDropdown = MakeDropdown(new[]
        {
            "All maps (Global)", "Single map", "Multiple maps"
        }, (int)_settings.ScopeKind);
        AddField("Scope:", _scopeDropdown.gameObject);

        // Size dropdown
        _sizeDropdown = MakeDropdown(new[] { "3×3", "4×4", "5×5", "6×6", "7×7" },
            Array.IndexOf(new[] { 3, 4, 5, 6, 7 }, _settings.Size) < 0 ? 2 : Array.IndexOf(new[] { 3, 4, 5, 6, 7 }, _settings.Size));
        AddField("Card size:", _sizeDropdown.gameObject);

        // Toggle key dropdown
        var keyOptions = new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" };
        var keyIdx = Array.IndexOf(keyOptions, _settings.ToggleKey.ToString());
        if (keyIdx < 0) keyIdx = 0;
        _keyDropdown = MakeDropdown(keyOptions, keyIdx);
        AddField("Toggle key:", _keyDropdown.gameObject);

        // Drafts folder path input
        _draftsPathInput = MakeInputField(_settings.DraftsFolderPath);
        AddField("Drafts folder:", _draftsPathInput.gameObject);

        // Checkboxes
        _includeSizesToggle = MakeToggle("Include fish sizes (Tiny–Trophy)", _settings.IncludeSizes);
        AddField("", _includeSizesToggle.gameObject);

        _preferLatinToggle = MakeToggle("Show Latin names", _settings.PreferLatin);
        AddField("", _preferLatinToggle.gameObject);

        _autoMarkToggle = MakeToggle("Auto-mark from FisherHUB drafts", _settings.AutoMarkEnabled);
        AddField("", _autoMarkToggle.gameObject);

        // Buttons — register GameObjects for click detection via EventSystem raycast
        var btnRow = new GameObject("ButtonRow");
        btnRow.transform.SetParent(layout.transform, false);
        var brl = btnRow.AddComponent<HorizontalLayoutGroup>();
        brl.childAlignment = TextAnchor.MiddleCenter;
        brl.childForceExpandWidth = true;
        brl.childForceExpandHeight = false;
        brl.spacing = 16;
        var brrt = btnRow.GetComponent<RectTransform>();
        brrt.sizeDelta = new Vector2(460, 40);

        var saveBtn = MakeButton("Save", () => { ApplyFields(); SetVisible(false); });
        saveBtn.transform.SetParent(btnRow.transform, false);
        RegisterClickable(saveBtn.gameObject, () => { ApplyFields(); SetVisible(false); });

        var cancelBtn = MakeButton("Cancel", () => SetVisible(false));
        cancelBtn.transform.SetParent(btnRow.transform, false);
        RegisterClickable(cancelBtn.gameObject, () => SetVisible(false));
    }

    private Dropdown MakeDropdown(string[] options, int selectedIndex)
    {
        var go = new GameObject("Dropdown");
        var dd = go.AddComponent<Dropdown>();
        // Dropdown has no direct font property; set up a minimal template with a Text component
        var templateGo = new GameObject("Template");
        templateGo.transform.SetParent(go.transform, false);
        var templateText = templateGo.AddComponent<Text>();
        templateText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        templateText.fontSize = 14;
        templateText.alignment = TextAnchor.MiddleLeft;
        var templateRect = templateGo.GetComponent<RectTransform>();
        templateRect.sizeDelta = new Vector2(280, 30);
        dd.template = templateRect;
        foreach (var o in options) dd.options.Add(new Dropdown.OptionData(o));
        dd.value = Mathf.Clamp(selectedIndex, 0, options.Length - 1);
        dd.RefreshShownValue();
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 30);
        return dd;
    }

    private InputField MakeInputField(string text)
    {
        var go = new GameObject("InputField");
        var input = go.AddComponent<InputField>();
        input.text = text;
        // InputField has no direct font property; set via textComponent instead
        input.textComponent = go.AddComponent<Text>();
        input.textComponent.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        input.textComponent.fontSize = 14;
        input.textComponent.color = Color.white;
        var placeholder = new GameObject("Placeholder");
        var phTxt = placeholder.AddComponent<Text>();
        phTxt.text = "e.g. E:\\\\SteamLibrary\\\\...";
        phTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        phTxt.fontSize = 12;
        phTxt.color = new Color(0.6f, 0.6f, 0.6f);
        placeholder.transform.SetParent(go.transform, false);
        input.targetGraphic = go.AddComponent<Image>();
        input.targetGraphic.color = new Color(0.2f, 0.23f, 0.26f, 1f);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 30);
        return input;
    }

    private Toggle MakeToggle(string label, bool isOn)
    {
        var go = new GameObject("Toggle");
        var toggle = go.AddComponent<Toggle>();
        toggle.isOn = isOn;
        var labelGo = new GameObject("Label");
        var txt = labelGo.AddComponent<Text>();
        txt.text = label;
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.fontSize = 14;
        txt.color = Color.white;
        labelGo.transform.SetParent(go.transform, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280, 30);
        return toggle;
    }

    private Button MakeButton(string text, Action onClick)
    {
        var go = new GameObject("Button");
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = go.AddComponent<Image>();
        btn.targetGraphic.color = new Color(0.2f, 0.45f, 0.8f, 1f);
        var txtGo = new GameObject("Text");
        var txt = txtGo.AddComponent<Text>();
        txt.text = text;
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.fontSize = 14;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        txtGo.transform.SetParent(go.transform, false);
        // Button click handled by RegisterClickable + CheckClicks (UnityAction not a real delegate in IL2CPP)
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(140, 32);
        return btn;
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_root != null) _root.SetActive(_visible);
    }
}

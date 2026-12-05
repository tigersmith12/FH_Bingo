using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_Bingo
{
    /// <summary>
    /// View for a single setting control.
    /// </summary>
    class ControlView
    {
        public GameObject Go;
        public Image Background;
        public Text Label;
    }

    /// <summary>
    /// In-game settings popup opened from the cog wheel button.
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
        private bool _createdRoot = false;

        // Control state (synced from/to settings)
        private int _scopeIdx;
        private int _sizeIdx;
        private int _languageIdx;
        private bool _includeLatin;
        private bool _hideImages;

        // Dropdown popup state — one popup at a time
        private GameObject _dropdownPopup = null;

        // Clickables registered for EventSystem raycast polling
        private readonly List<(GameObject go, Action onClick)> _clickables = new();

        // Cog wheel button (always visible, separate from hidden settings root)
        private GameObject _cogButton;

        public SettingsUI(BingoMod mod, ModSettings settings)
        {
            _mod = mod;
            _settings = settings;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // Settings panel — starts hidden
            _root = new GameObject("FH_Bingo_Settings");
            EnsureComponent<RectTransform>(_root);
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.SetActive(false);

            // CreateRoot() is deferred to first toggle — lazy UI creation.
            // CreateCogButton() builds the always-visible cog button now.
            CreateCogButton();
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var comp = go.GetComponent<T>();
            if (comp == null) comp = go.AddComponent<T>();
            return comp;
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public void ToggleVisible()
        {
            _visible = !_visible;
            if (_root != null) _root.SetActive(_visible);
            if (_visible)
            {
                // Lazy: build the settings UI on first open.
                if (!_createdRoot) { try { CreateRoot(); } catch (Exception ex) { UnityEngine.Debug.LogError("[FH Bingo] SettingsUI.CreateRoot failed: " + ex); throw; } _createdRoot = true; }
                SyncFromSettings();
            }
        }

        public bool IsVisible => _visible;

        public void DestroyRoot()
        {
            if (_root != null) { UnityEngine.Object.Destroy(_root); _root = null; }
            if (_cogButton != null) { UnityEngine.Object.Destroy(_cogButton); _cogButton = null; }
        }

        /// <summary>
        /// Poll for mouse clicks via EventSystem raycast.
        /// Called from BingoMod.OnUpdate.
        /// </summary>
        public void CheckClicks()
        {
            if (!Input.GetMouseButtonDown(0)) return;
            if (EventSystem.current == null) return;

            var pointerData = new PointerEventData(EventSystem.current);
            pointerData.position = Input.mousePosition;
            var results = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);

            foreach (var result in results)
            {
                var go = result.gameObject;
                while (go != null)
                {
                    foreach (var pair in _clickables)
                    {
                        if (go == pair.go)
                        {
                            pair.onClick?.Invoke();
                            return;
                        }
                    }
                    go = go.transform.parent?.gameObject;
                }
            }

            // Click outside dropdown → close it
            if (_dropdownPopup != null)
            {
                UnityEngine.Object.Destroy(_dropdownPopup);
                _dropdownPopup = null;
            }
        }

        public void RegisterClickable(GameObject go, Action onClick)
        {
            _clickables.Add((go, onClick));
        }

        // ------------------------------------------------------------------
        // Settings sync
        // ------------------------------------------------------------------

        private void SyncFromSettings()
        {
            _scopeIdx = (int)_settings.ScopeKind;
            _sizeIdx = Array.IndexOf(new[] { 3, 4, 5, 6, 7 }, _settings.Size);
            if (_sizeIdx < 0) _sizeIdx = 2;
            _languageIdx = _settings.PreferLatin ? 1 : 0;
            _includeLatin = _settings.PreferLatin;
            _hideImages = _settings.HideImages;
        }

        private void SyncToSettings()
        {
            var scopeOptions = new CardScope[] { CardScope.Map, CardScope.Global };
            _settings.ScopeKind = scopeOptions[Mathf.Clamp(_scopeIdx, 0, 1)];

            var sizes = new[] { 3, 4, 5, 6, 7 };
            _settings.Size = sizes[Mathf.Clamp(_sizeIdx, 0, sizes.Length - 1)];

            _settings.PreferLatin = _includeLatin;
            _settings.HideImages = _hideImages;
        }

        // ------------------------------------------------------------------
        // UI construction
        // ------------------------------------------------------------------

        private void CreateRoot()
        {
            // Canvas
            _canvas = EnsureComponent<Canvas>(_root);
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 300;
            EnsureComponent<GraphicRaycaster>(_root);

            // Dim background
            var bg = NewUI("Background", _root.transform);
            var bgImg = EnsureComponent<Image>(bg);
            bgImg.color = new Color(0, 0, 0, 0.65f);
            SetRect(bg,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            // Panel — centered
            var panel = NewUI("Panel", _root.transform);
            var pImg = EnsureComponent<Image>(panel);
            pImg.color = new Color(0.10f, 0.13f, 0.16f, 0.98f);
            SetRect(panel,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(480, 520));

            var layout = NewUI("Layout", panel.transform);
            var vl = EnsureComponent<VerticalLayoutGroup>(layout);
            vl.childAlignment = TextAnchor.MiddleCenter;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(30, 30, 30, 30);
            vl.spacing = 10;
            SetRect(layout,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            // Title
            var titleGo = NewUI("Title", layout.transform);
            var tTxt = EnsureComponent<Text>(titleGo);
            tTxt.text = "FH Bingo Settings";
            tTxt.font = _font;
            tTxt.fontSize = 22;
            tTxt.alignment = TextAnchor.MiddleCenter;
            tTxt.color = Color.white;
            SetRect(titleGo, sizeDelta: new Vector2(420, 36));

            void AddField(string labelText, GameObject control)
            {
                var row = NewUI("Row", layout.transform);
                var rl = EnsureComponent<HorizontalLayoutGroup>(row);
                rl.childAlignment = TextAnchor.MiddleLeft;
                rl.childForceExpandWidth = true;
                rl.childForceExpandHeight = false;
                rl.spacing = 10;
                SetRect(row, sizeDelta: new Vector2(420, 40));

                var labGo = NewUI("Label", row.transform);
                var labTxt = EnsureComponent<Text>(labGo);
                labTxt.text = labelText;
                labTxt.font = _font;
                labTxt.fontSize = 13;
                labTxt.alignment = TextAnchor.MiddleLeft;
                labTxt.color = new Color(0.8f, 0.85f, 0.9f);
                SetRect(labGo, sizeDelta: new Vector2(140, 30));

                control.transform.SetParent(row.transform, false);
            }

            // Map dropdown
            var mapOpts = new[] { "Single map", "Global (all maps)" };
            var mapCtrl = MakeDropdown(mapOpts, _scopeIdx,
                idx => { _scopeIdx = idx; CloseDropdown(); });
            AddField("Map:", mapCtrl);

            // Grid size dropdown
            var sizeOpts = new[] { "3×3", "4×4", "5×5", "6×6", "7×7" };
            var sizeCtrl = MakeDropdown(sizeOpts, _sizeIdx,
                idx => { _sizeIdx = idx; CloseDropdown(); });
            AddField("Grid size:", sizeCtrl);

            // Language dropdown (English / Latin)
            var langOpts = new[] { "English", "Latin" };
            var langCtrl = MakeDropdown(langOpts, _languageIdx,
                idx => { _languageIdx = idx; _includeLatin = (idx == 1); CloseDropdown(); });
            AddField("Language:", langCtrl);

            // Toggle: Show Latin names
            var latinRow = MakeToggle("Show Latin names", _includeLatin,
                () => { _includeLatin = !_includeLatin; });
            AddField("", latinRow);

            // Toggle: Hide fish images
            var hideRow = MakeToggle("Hide fish images", _hideImages,
                () => { _hideImages = !_hideImages; });
            AddField("", hideRow);

            // Spacer
            var spacer = NewUI("Spacer", layout.transform);
            SetRect(spacer, sizeDelta: new Vector2(420, 20));

            // Buttons
            var btnRow = NewUI("ButtonRow", layout.transform);
            var brl = EnsureComponent<HorizontalLayoutGroup>(btnRow);
            brl.childAlignment = TextAnchor.MiddleCenter;
            brl.childForceExpandWidth = true;
            brl.childForceExpandHeight = false;
            brl.spacing = 14;
            SetRect(btnRow, sizeDelta: new Vector2(420, 36));

            var saveBtn = MakeButton("Save", () => { SyncToSettings(); _mod.SaveSettings(); _mod.RebuildCard(); SetVisible(false); });
            saveBtn.transform.SetParent(btnRow.transform, false);

            var closeBtn = MakeButton("Close", () => SetVisible(false));
            closeBtn.transform.SetParent(btnRow.transform, false);
        }

        // ------------------------------------------------------------------
        // Cog wheel button (always visible top-right)
        // ------------------------------------------------------------------

        private void CreateCogButton()
        {
            // Dedicated always-active canvas so the cog renders even when the
            // settings panel root is inactive. UI Image/Text only render under a Canvas.
            var cogCanvas = new GameObject("FH_Bingo_CogCanvas");
            var canvas = cogCanvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400; // above the card UI
            cogCanvas.AddComponent<GraphicRaycaster>();
            UnityEngine.Object.DontDestroyOnLoad(cogCanvas);

            var go = new GameObject("FH_Bingo_CogButton");
            go.transform.SetParent(cogCanvas.transform, false);
            EnsureComponent<RectTransform>(go);
            UnityEngine.Object.DontDestroyOnLoad(go);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-20, -20);
            rt.sizeDelta = new Vector2(44, 44);

            var img = EnsureComponent<Image>(go);
            img.color = new Color(0.2f, 0.45f, 0.8f, 1f);

            var txtGo = NewUI("CogText", go.transform);
            var txt = EnsureComponent<Text>(txtGo);
            txt.text = "⚙";
            txt.font = _font;
            txt.fontSize = 24;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            SetRect(txtGo,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            RegisterClickable(go, () => ToggleVisible());
            _cogButton = go;
        }

        // ------------------------------------------------------------------
        // Dropdown control
        // ------------------------------------------------------------------

        private GameObject MakeDropdown(string[] options, int selectedIndex, Action<int> onSelect)
        {
            var container = NewUI("DropdownContainer");
            EnsureComponent<VerticalLayoutGroup>(container);
            var crt = container.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(260, 32);

            // Value button
            var btn = NewUI("Button", container.transform);
            var bImg = EnsureComponent<Image>(btn);
            bImg.color = new Color(0.18f, 0.21f, 0.25f, 1f);
            SetRect(btn, sizeDelta: new Vector2(260, 32));
            EnsureComponent<LayoutElement>(btn);

            var txtGo = NewUI("Text", btn.transform);
            var txt = EnsureComponent<Text>(txtGo);
            txt.text = options[Mathf.Clamp(selectedIndex, 0, options.Length - 1)];
            txt.font = _font;
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = Color.white;
            SetRect(txtGo,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

            // Popup panel (starts hidden)
            var popup = NewUI("Popup", container.transform);
            var pImg = EnsureComponent<Image>(popup);
            pImg.color = new Color(0.15f, 0.18f, 0.22f, 1f);
            var pv = EnsureComponent<VerticalLayoutGroup>(popup);
            pv.childAlignment = TextAnchor.MiddleLeft;
            pv.childForceExpandWidth = true;
            pv.childForceExpandHeight = false;
            pv.spacing = 0;
            pv.padding = new RectOffset(0, 0, 2, 2);
            SetRect(popup, sizeDelta: new Vector2(260, 0));
            popup.SetActive(false);

            for (int i = 0; i < options.Length; i++)
            {
                int optIdx = i;
                var optGo = NewUI("Option", popup.transform);
                var oImg = EnsureComponent<Image>(optGo);
                oImg.color = (i == selectedIndex) ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.18f, 0.21f, 0.25f, 1f);
                SetRect(optGo, sizeDelta: new Vector2(260, 28));
                EnsureComponent<LayoutElement>(optGo);

                var optTxtGo = NewUI("Text", optGo.transform);
                var oTxt = EnsureComponent<Text>(optTxtGo);
                oTxt.text = options[i];
                oTxt.font = _font;
                oTxt.fontSize = 14;
                oTxt.alignment = TextAnchor.MiddleLeft;
                oTxt.color = Color.white;
                SetRect(optTxtGo,
                    anchorMin: Vector2.zero, anchorMax: Vector2.one,
                    offsetMin: new Vector2(8, 0), offsetMax: new Vector2(-8, 0));

                RegisterClickable(optGo, () =>
                {
                    txt.text = options[optIdx];
                    onSelect(optIdx);
                    if (_dropdownPopup != null)
                    {
                        UnityEngine.Object.Destroy(_dropdownPopup);
                        _dropdownPopup = null;
                    }
                });
            }

            RegisterClickable(btn, () =>
            {
                if (_dropdownPopup != null)
                {
                    UnityEngine.Object.Destroy(_dropdownPopup);
                    _dropdownPopup = null;
                }
                else
                {
                    _dropdownPopup = popup;
                    popup.SetActive(true);
                }
            });

            return container;
        }

        // ------------------------------------------------------------------
        // Toggle control
        // ------------------------------------------------------------------

        private GameObject MakeToggle(string label, bool isOn, Action onClick)
        {
            var row = NewUI("ToggleRow");
            var rl = EnsureComponent<HorizontalLayoutGroup>(row);
            rl.childAlignment = TextAnchor.MiddleLeft;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = false;
            rl.spacing = 8;
            SetRect(row, sizeDelta: new Vector2(260, 30));

            var bgGo = NewUI("Bg", row.transform);
            var bImg = EnsureComponent<Image>(bgGo);
            bImg.color = isOn ? new Color(0.2f, 0.45f, 0.8f, 1f) : new Color(0.15f, 0.18f, 0.22f, 1f);
            SetRect(bgGo, sizeDelta: new Vector2(24, 24));
            EnsureComponent<LayoutElement>(bgGo);

            var checkGo = NewUI("Check", bgGo.transform);
            var cTxt = EnsureComponent<Text>(checkGo);
            cTxt.text = isOn ? "✓" : "✗";
            cTxt.font = _font;
            cTxt.fontSize = 14;
            cTxt.alignment = TextAnchor.MiddleCenter;
            cTxt.color = Color.white;
            SetRect(checkGo,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            var labGo = NewUI("Label", row.transform);
            var lTxt = EnsureComponent<Text>(labGo);
            lTxt.text = label;
            lTxt.font = _font;
            lTxt.fontSize = 13;
            lTxt.alignment = TextAnchor.MiddleLeft;
            lTxt.color = Color.white;
            SetRect(labGo, sizeDelta: new Vector2(200, 30));

            RegisterClickable(bgGo, onClick);
            RegisterClickable(labGo, onClick);
            return row;
        }

        // ------------------------------------------------------------------
        // Button control
        // ------------------------------------------------------------------

        private GameObject MakeButton(string text, Action onClick)
        {
            var go = NewUI("Button");
            var bImg = EnsureComponent<Image>(go);
            bImg.color = new Color(0.2f, 0.45f, 0.8f, 1f);
            SetRect(go, sizeDelta: new Vector2(130, 32));
            EnsureComponent<LayoutElement>(go);

            var txtGo = NewUI("Text", go.transform);
            var txt = EnsureComponent<Text>(txtGo);
            txt.text = text;
            txt.font = _font;
            txt.fontSize = 13;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            SetRect(txtGo,
                anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            RegisterClickable(go, onClick);
            return go;
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private void CloseDropdown()
        {
            if (_dropdownPopup != null)
            {
                UnityEngine.Object.Destroy(_dropdownPopup);
                _dropdownPopup = null;
            }
        }

        private static GameObject NewUI(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            EnsureComponent<RectTransform>(go);
            if (parent != null)
                go.transform.SetParent(parent, false);
            return go;
        }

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
    }
}

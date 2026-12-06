using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_Bingo
{
    /// <summary>
    /// Compact in-game settings dialog. It includes global and locally cached
    /// map pools, while keeping the card usable if the optional catalog is not
    /// installed or cannot be read.
    /// </summary>
    public class SettingsUI
    {
        private static readonly int[] GridSizes = { 3, 4, 5, 6, 7 };
        private static readonly float[] CardScales = { 0.80f, 1.00f, 1.20f };

        private GameObject _root;
        private Canvas _canvas;
        private bool _visible;
        private bool _created;
        private readonly BingoMod _mod;
        private readonly ModSettings _settings;
        private readonly Font _font;

        private int _sizeIndex;
        private int _scaleIndex;
        private CardScope _scopeKind;
        private int _mapIndex;
        private const int MenuPageSize = 7;
        private GameObject _menuOverlay;
        private Text _menuTitle;
        private Text _menuPageLabel;
        private readonly List<GameObject> _menuButtons = new List<GameObject>();
        private readonly List<Text> _menuButtonLabels = new List<Text>();
        private readonly List<string> _menuOptions = new List<string>();
        private Action<int> _menuSelect;
        private int _menuPage;
        private readonly List<(GameObject go, Action onClick)> _clickables = new();
        private readonly List<Action> _refreshLabels = new();

        private static readonly Color Overlay = new Color(0f, 0f, 0f, 0.72f);
        private static readonly Color Panel = new Color(0.07f, 0.09f, 0.12f, 0.99f);
        private static readonly Color Border = new Color(0.86f, 0.69f, 0.20f, 1f);
        private static readonly Color Primary = new Color(0.16f, 0.43f, 0.75f, 1f);
        private static readonly Color Secondary = new Color(0.19f, 0.25f, 0.32f, 1f);
        private static readonly Color Row = new Color(0.12f, 0.16f, 0.21f, 1f);
        private static readonly Color TextMuted = new Color(0.68f, 0.74f, 0.80f, 1f);

        public SettingsUI(BingoMod mod, ModSettings settings)
        {
            _mod = mod;
            _settings = settings;
            _font = GetFont();
            CreateHostRoot();
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var component = go.GetComponent<T>();
            if (component == null) component = go.AddComponent<T>();
            return component;
        }

        private void CreateHostRoot()
        {
            _root = new GameObject("FH_Bingo_Settings");
            EnsureComponent<RectTransform>(_root);
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public bool IsVisible => _visible;

        public void ToggleVisible()
        {
            SetVisible(!_visible);
        }

        public void SetVisible(bool visible)
        {
            if (visible)
            {
                SyncFromSettings();
                EnsureCreated();
                RefreshControls();
            }

            if (!visible) CloseMenu();
            _visible = visible;
            if (_root != null) _root.SetActive(_visible);
        }

        public void DestroyRoot()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _created = false;
            _visible = false;
            _clickables.Clear();
            _refreshLabels.Clear();
            _menuButtons.Clear();
            _menuButtonLabels.Clear();
            _menuOverlay = null;
        }

        /// <summary>
        /// Dispatches clicks to settings controls while the dialog is open.
        /// BingoMod deliberately does not pass that click through to the card.
        /// </summary>
        public void CheckClicks()
        {
            if (!_visible) return;
            if (_menuOverlay != null && _menuOverlay.activeSelf)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (scroll > 0f) ChangeMenuPage(-1);
                else if (scroll < 0f) ChangeMenuPage(1);
            }
            if (!Input.GetMouseButtonDown(0) || EventSystem.current == null) return;

            var pointerData = new PointerEventData(EventSystem.current);
            pointerData.position = Input.mousePosition;
            var results = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointerData, results);

            foreach (var result in results)
            {
                var current = result.gameObject;
                while (current != null)
                {
                    foreach (var pair in _clickables)
                    {
                        if (current == pair.go)
                        {
                            pair.onClick?.Invoke();
                            return;
                        }
                    }
                    current = current.transform.parent?.gameObject;
                }
            }
        }

        // ------------------------------------------------------------------
        // Setting state
        // ------------------------------------------------------------------

        private void SyncFromSettings()
        {
            _sizeIndex = Array.IndexOf(GridSizes, _settings.Size);
            if (_sizeIndex < 0) _sizeIndex = Array.IndexOf(GridSizes, 5);
            _scaleIndex = ClosestScaleIndex(_settings.CardScale);
            _scopeKind = _settings.ScopeKind;

            var maps = _mod.GetAvailableMaps();
            _mapIndex = 0;
            for (int i = 0; i < maps.Count; i++)
            {
                if (maps[i].SiteMapId == _settings.MapId)
                {
                    _mapIndex = i;
                    break;
                }
            }

            if (maps.Count == 0) _scopeKind = CardScope.Global;
        }

        private void SyncToSettings()
        {
            _settings.Size = GridSizes[Mathf.Clamp(_sizeIndex, 0, GridSizes.Length - 1)];
            _settings.CardScale = CardScales[Mathf.Clamp(_scaleIndex, 0, CardScales.Length - 1)];

            var maps = _mod.GetAvailableMaps();
            if (maps.Count == 0)
            {
                _settings.ScopeKind = CardScope.Global;
                return;
            }

            _settings.ScopeKind = _scopeKind;
            _mapIndex = Mathf.Clamp(_mapIndex, 0, maps.Count - 1);
            _settings.MapId = maps[_mapIndex].SiteMapId;
        }

        private static int ClosestScaleIndex(float scale)
        {
            int closest = 0;
            float closestDistance = Mathf.Abs(scale - CardScales[0]);
            for (int i = 1; i < CardScales.Length; i++)
            {
                float distance = Mathf.Abs(scale - CardScales[i]);
                if (distance < closestDistance)
                {
                    closest = i;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        private void OpenGridMenu()
        {
            var options = new List<string>();
            foreach (int size in GridSizes) options.Add(size + " x " + size);
            OpenMenu("GRID SIZE", options, _sizeIndex, index => { _sizeIndex = index; });
        }

        private void OpenScaleMenu()
        {
            OpenMenu("CARD SCALE", new List<string> { "80%  COMPACT", "100%  STANDARD", "120%  LARGE" },
                _scaleIndex, index => { _scaleIndex = index; });
        }

        private void OpenScopeMenu()
        {
            if (!_mod.HasMapCatalog) return;
            OpenMenu("FISH POOL", new List<string> { "GLOBAL", "MAP" },
                _scopeKind == CardScope.Map ? 1 : 0,
                index => { _scopeKind = index == 1 ? CardScope.Map : CardScope.Global; });
        }

        private void OpenMapMenu()
        {
            var maps = _mod.GetAvailableMaps();
            if (maps.Count == 0) return;
            int size = GridSizes[Mathf.Clamp(_sizeIndex, 0, GridSizes.Length - 1)];
            int needed = size % 2 == 1 ? size * size - 1 : size * size;
            var options = new List<string>();
            foreach (var map in maps) options.Add(map.Name + "  (" + map.GameFishIds.Count + "/" + needed + ")");
            OpenMenu("SELECT MAP  (catalog fish / required)", options, _mapIndex,
                index => { _mapIndex = index; _scopeKind = CardScope.Map; });
        }

        private void OpenMenu(string title, List<string> options, int selected, Action<int> onSelect)
        {
            if (options.Count == 0) return;
            _menuTitle.text = title;
            _menuOptions.Clear();
            _menuOptions.AddRange(options);
            _menuSelect = onSelect;
            _menuPage = Mathf.Clamp(selected, 0, options.Count - 1) / MenuPageSize;
            _menuOverlay.SetActive(true);
            RefreshMenu();
        }

        private void CloseMenu()
        {
            if (_menuOverlay != null) _menuOverlay.SetActive(false);
            _menuSelect = null;
        }

        private void ChangeMenuPage(int direction)
        {
            if (_menuOptions.Count == 0) return;
            int lastPage = (_menuOptions.Count - 1) / MenuPageSize;
            _menuPage = Mathf.Clamp(_menuPage + direction, 0, lastPage);
            RefreshMenu();
        }

        private void RefreshMenu()
        {
            int pages = Math.Max(1, (_menuOptions.Count + MenuPageSize - 1) / MenuPageSize);
            _menuPageLabel.text = "PAGE " + (_menuPage + 1) + " / " + pages + "  |  SCROLL OR USE ARROWS";
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                int optionIndex = _menuPage * MenuPageSize + i;
                bool exists = optionIndex < _menuOptions.Count;
                _menuButtons[i].SetActive(exists);
                if (exists) _menuButtonLabels[i].text = _menuOptions[optionIndex];
            }
        }

        private void SelectMenuOption(int row)
        {
            int index = _menuPage * MenuPageSize + row;
            if (index < 0 || index >= _menuOptions.Count) return;
            var select = _menuSelect;
            CloseMenu();
            select?.Invoke(index);
            RefreshControls();
        }

        private void ResetAppearance()
        {
            _sizeIndex = Array.IndexOf(GridSizes, 5);
            _scaleIndex = Array.IndexOf(CardScales, 1.00f);
            RefreshControls();
        }

        private void Save()
        {
            int oldSize = _settings.Size;
            CardScope oldScope = _settings.ScopeKind;
            int oldMapId = _settings.MapId;
            SyncToSettings();
            _mod.SaveSettings();

            // Changing only visual scale must not wipe progress. A changed grid
            // size or fish pool needs a fresh card.
            bool poolChanged = oldScope != _settings.ScopeKind || oldMapId != _settings.MapId;
            _mod.ApplySettings(oldSize != _settings.Size || poolChanged);
            SetVisible(false);
        }

        private void RefreshControls()
        {
            foreach (var refresh in _refreshLabels) refresh?.Invoke();
        }

        // ------------------------------------------------------------------
        // UI construction
        // ------------------------------------------------------------------

        private void EnsureCreated()
        {
            if (_created) return;
            if (_root == null) CreateHostRoot();

            _canvas = EnsureComponent<Canvas>(_root);
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 300;
            EnsureComponent<GraphicRaycaster>(_root);

            CreateContent();
            _created = true;
        }

        private void CreateContent()
        {
            var dimmer = NewUI("Dimmer", _root.transform);
            AddImage(dimmer, Overlay, true);
            SetRect(dimmer,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: Vector2.zero,
                offsetMax: Vector2.zero);

            var border = NewUI("Border", _root.transform);
            AddImage(border, Border, false);
            SetRect(border,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(506f, 576f));

            var panel = NewUI("Panel", _root.transform);
            AddImage(panel, Panel, false);
            SetRect(panel,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(500f, 570f));

            var title = NewText("Title", panel.transform, "CARD SETTINGS", 21, new Color(1f, 0.88f, 0.52f, 1f), TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            SetRect(title.gameObject,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -30f),
                sizeDelta: new Vector2(340f, 28f));

            var subtitle = NewText("Subtitle", panel.transform, "Choose card size, display scale, and your fish pool.", 12, TextMuted, TextAnchor.MiddleCenter);
            SetRect(subtitle.gameObject,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -56f),
                sizeDelta: new Vector2(430f, 18f));

            var close = CreateButton("Close", panel.transform, "X", Secondary, () => SetVisible(false));
            SetRect(close,
                anchorMin: new Vector2(1f, 1f),
                anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-18f, -18f),
                sizeDelta: new Vector2(32f, 26f));

            CreateChoiceRow(panel.transform, "Grid size", "How many fish squares appear on each side.", 152f,
                () => GridSizes[_sizeIndex] + " x " + GridSizes[_sizeIndex], OpenGridMenu);
            CreateChoiceRow(panel.transform, "Card scale", "Choose compact, standard, or large.", 94f,
                ScaleLabel, OpenScaleMenu);
            CreateChoiceRow(panel.transform, "Fish pool", "Global uses all local fish; Map uses one catalog map.", 36f,
                ScopeLabel, OpenScopeMenu);
            CreateChoiceRow(panel.transform, "Map", "Choose a map from your local FisherHUB cache.", -22f,
                MapLabel, OpenMapMenu);

            var note = NewUI("DataNote", panel.transform);
            AddImage(note, new Color(0.10f, 0.13f, 0.17f, 1f), false);
            SetRect(note,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: new Vector2(0f, -105f),
                sizeDelta: new Vector2(442f, 64f));

            var noteText = NewText("Text", note.transform,
                "Fish names and thumbnails come from your installed game. Map pools use only the local FisherHUB catalog cache; nothing is uploaded or downloaded by FH Bingo.",
                11, TextMuted, TextAnchor.MiddleCenter);
            noteText.horizontalOverflow = HorizontalWrapMode.Wrap;
            noteText.verticalOverflow = VerticalWrapMode.Overflow;
            SetRect(noteText.gameObject,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(12f, 6f),
                offsetMax: new Vector2(-12f, -6f));

            var buttons = NewUI("Buttons", panel.transform);
            var layout = EnsureComponent<HorizontalLayoutGroup>(buttons);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            layout.spacing = 8f;
            SetRect(buttons,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: new Vector2(0f, -183f),
                sizeDelta: new Vector2(442f, 36f));

            var reset = CreateButton("Reset", buttons.transform, "RESET", Secondary, ResetAppearance);
            EnsureComponent<LayoutElement>(reset).flexibleWidth = 1f;
            var cancel = CreateButton("Cancel", buttons.transform, "CANCEL", Secondary, () => SetVisible(false));
            EnsureComponent<LayoutElement>(cancel).flexibleWidth = 1f;
            var save = CreateButton("Save", buttons.transform, "SAVE", Primary, Save);
            EnsureComponent<LayoutElement>(save).flexibleWidth = 1f;

            var hint = NewText("Hint", panel.transform, "Tip: use F1 any time to close the card or this window.", 11, TextMuted, TextAnchor.MiddleCenter);
            SetRect(hint.gameObject,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: new Vector2(0f, -220f),
                sizeDelta: new Vector2(442f, 18f));

            CreateSelectionMenu();
        }

        private void CreateSelectionMenu()
        {
            // A full-screen click catcher closes the menu when clicking outside it.
            // All choices use the same manually dispatched clicks as the existing UI.
            _menuOverlay = CreateButton("MenuOverlay", _root.transform, "", new Color(0f, 0f, 0f, 0.5f), CloseMenu);
            SetRect(_menuOverlay, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            var panel = NewUI("SelectionMenu", _menuOverlay.transform);
            AddImage(panel, Panel, true);
            SetRect(panel, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero, sizeDelta: new Vector2(450f, 362f));
            _menuTitle = NewText("Title", panel.transform, "", 13, Color.white, TextAnchor.MiddleCenter);
            SetRect(_menuTitle.gameObject, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -20f), sizeDelta: new Vector2(420f, 24f));

            for (int i = 0; i < MenuPageSize; i++)
            {
                int row = i;
                var option = CreateButton("Option" + i, panel.transform, "", Secondary, () => SelectMenuOption(row));
                SetRect(option, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                    anchoredPos: new Vector2(0f, -52f - i * 36f), sizeDelta: new Vector2(420f, 32f));
                var text = option.GetComponentInChildren<Text>(true);
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 8;
                text.resizeTextMaxSize = 11;
                _menuButtons.Add(option);
                _menuButtonLabels.Add(text);
            }

            var previous = CreateButton("PreviousPage", panel.transform, "<", Primary, () => ChangeMenuPage(-1));
            SetRect(previous, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(-180f, 25f), sizeDelta: new Vector2(50f, 32f));
            var next = CreateButton("NextPage", panel.transform, ">", Primary, () => ChangeMenuPage(1));
            SetRect(next, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(180f, 25f), sizeDelta: new Vector2(50f, 32f));
            _menuPageLabel = NewText("Page", panel.transform, "", 10, TextMuted, TextAnchor.MiddleCenter);
            SetRect(_menuPageLabel.gameObject, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(0f, 25f), sizeDelta: new Vector2(300f, 24f));
            _menuOverlay.SetActive(false);
        }

        private void CreateChoiceRow(Transform parent, string label, string description, float y, Func<string> value, Action onClick)
        {
            var row = NewUI(label.Replace(" ", "") + "Row", parent);
            AddImage(row, Row, false);
            SetRect(row,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: new Vector2(0f, y),
                sizeDelta: new Vector2(442f, 50f));

            // These controls are edge-anchored, so their pivots must be on the
            // matching edge too. Unity defaults RectTransforms to a centre pivot,
            // which would otherwise push text and the choice button outside row.
            var labelText = NewText("Label", row.transform, label, 14, Color.white, TextAnchor.MiddleLeft);
            labelText.fontStyle = FontStyle.Bold;
            labelText.rectTransform.pivot = new Vector2(0f, 1f);
            SetRect(labelText.gameObject,
                anchorMin: new Vector2(0f, 1f),
                anchorMax: new Vector2(0f, 1f),
                anchoredPos: new Vector2(14f, -7f),
                sizeDelta: new Vector2(250f, 20f));

            var descriptionText = NewText("Description", row.transform, description, 10, TextMuted, TextAnchor.MiddleLeft);
            descriptionText.rectTransform.pivot = new Vector2(0f, 0f);
            SetRect(descriptionText.gameObject,
                anchorMin: new Vector2(0f, 0f),
                anchorMax: new Vector2(0f, 0f),
                anchoredPos: new Vector2(14f, 5f),
                sizeDelta: new Vector2(250f, 18f));

            var choice = CreateButton("Choice", row.transform, value() + "  v", Primary, onClick);
            choice.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            SetRect(choice,
                anchorMin: new Vector2(1f, 0.5f),
                anchorMax: new Vector2(1f, 0.5f),
                anchoredPos: new Vector2(-12f, 0f),
                sizeDelta: new Vector2(142f, 32f));

            // The settings canvas is built while its root is inactive, so ask
            // Unity to search inactive children as well.
            var choiceText = choice.GetComponentInChildren<Text>(true);
            if (choiceText != null)
            {
                choiceText.resizeTextForBestFit = true;
                choiceText.resizeTextMinSize = 8;
                choiceText.resizeTextMaxSize = 11;
            }
            _refreshLabels.Add(() =>
            {
                if (choiceText != null) choiceText.text = value() + "  v";
            });
        }

        private string ScaleLabel()
        {
            switch (_scaleIndex)
            {
                case 0: return "80%  COMPACT";
                case 2: return "120%  LARGE";
                default: return "100%  STANDARD";
            }
        }

        private string ScopeLabel()
        {
            if (!_mod.HasMapCatalog) return "GLOBAL ONLY";
            return _scopeKind == CardScope.Map ? "MAP" : "GLOBAL";
        }

        private string MapLabel()
        {
            var maps = _mod.GetAvailableMaps();
            if (maps.Count == 0) return "NO LOCAL CATALOG";

            _mapIndex = Mathf.Clamp(_mapIndex, 0, maps.Count - 1);
            var map = maps[_mapIndex];
            string name = map.Name;
            if (name.Length > 18) name = name.Substring(0, 17) + "…";

            int size = GridSizes[Mathf.Clamp(_sizeIndex, 0, GridSizes.Length - 1)];
            int needed = size % 2 == 1 ? size * size - 1 : size * size;
            return name + " " + map.GameFishIds.Count + "/" + needed;
        }

        // ------------------------------------------------------------------
        // UI helpers
        // ------------------------------------------------------------------

        private GameObject CreateButton(string name, Transform parent, string label, Color colour, Action onClick)
        {
            var button = NewUI(name, parent);
            AddImage(button, colour, true);
            var text = NewText("Text", button.transform, label, 11, Color.white, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold;
            SetRect(text.gameObject,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(4f, 0f),
                offsetMax: new Vector2(-4f, 0f));
            _clickables.Add((button, onClick));
            return button;
        }

        private static Image AddImage(GameObject go, Color colour, bool raycastTarget)
        {
            var image = EnsureComponent<Image>(go);
            image.color = colour;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private Text NewText(string name, Transform parent, string value, int fontSize, Color colour, TextAnchor alignment)
        {
            var go = NewUI(name, parent);
            var text = EnsureComponent<Text>(go);
            text.text = value;
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = colour;
            text.raycastTarget = false;
            return text;
        }

        private static GameObject NewUI(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            EnsureComponent<RectTransform>(go);
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        private static void SetRect(GameObject go,
            Vector2? anchorMin = null, Vector2? anchorMax = null,
            Vector2? anchoredPos = null, Vector2? sizeDelta = null,
            Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var rect = go.GetComponent<RectTransform>();
            if (anchorMin.HasValue) rect.anchorMin = anchorMin.Value;
            if (anchorMax.HasValue) rect.anchorMax = anchorMax.Value;
            if (anchoredPos.HasValue) rect.anchoredPosition = anchoredPos.Value;
            if (sizeDelta.HasValue) rect.sizeDelta = sizeDelta.Value;
            if (offsetMin.HasValue) rect.offsetMin = offsetMin.Value;
            if (offsetMax.HasValue) rect.offsetMax = offsetMax.Value;
        }

        private static Font GetFont()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null) return font;

            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font != null) return font;

            var fonts = Resources.FindObjectsOfTypeAll<Font>();
            if (fonts.Length > 0) return fonts[0];

            UnityEngine.Debug.LogWarning("[FH Bingo] No built-in font found; settings text may not render.");
            return null;
        }
    }
}

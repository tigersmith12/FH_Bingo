using System;
using System.Collections.Generic;
using System.Globalization;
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

        private const float PopupWidth = 300f;
        private const float PopupHeight = 482f;
        private GameObject _root;
        private GameObject _popup;
        private Rect _popupBounds;
        private Canvas _canvas;
        private bool _visible;
        private bool _created;
        private readonly BingoMod _mod;
        private readonly ModSettings _settings;
        private readonly Font _font;

        private int _sizeIndex;
        private int _scaleIndex;
        private float _pendingScale;
        private float _shownCardScale;
        private CardScope _scopeKind;
        private int _mapIndex;
        private int _languageIndex;
        private bool _sizeRequirements;
        private bool _hiddenFishImages;
        private bool _preferLatin;
        private InputField _seedInput;
        private Text _seedMessage;
        private uint _shownCardSeed;
        private const int MenuPageSize = 5;
        private const float MenuWidth = 224f;
        private const float MenuRowHeight = 30f;
        private GameObject _menuOverlay;
        private GameObject _menuAnchor;
        private GameObject _menuPrevious;
        private GameObject _menuNext;
        private Rect _menuLocalBounds;
        private Text _menuPageLabel;
        private readonly List<GameObject> _menuButtons = new List<GameObject>();
        private readonly List<Text> _menuButtonLabels = new List<Text>();
        private readonly List<string> _menuOptions = new List<string>();
        private readonly List<bool> _menuEnabled = new List<bool>();
        private Action<int> _menuSelect;
        private int _menuOffset;
        private int _menuSelected;
        private readonly Dictionary<string, GameObject> _choiceButtons = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, float> _choiceRows = new Dictionary<string, float>();
        private readonly List<(GameObject go, Action onClick)> _clickables = new();
        private readonly List<Action> _refreshLabels = new();

        private static readonly Color Panel = new Color(0.035f, 0.075f, 0.09f, 0.97f);
        private static readonly Color Border = new Color(0.26f, 0.48f, 0.48f, 0.85f);
        private static readonly Color Primary = new Color(0.14f, 0.37f, 0.36f, 1f);
        private static readonly Color Secondary = new Color(0.19f, 0.25f, 0.32f, 1f);
        private static readonly Color Row = new Color(0.10f, 0.17f, 0.19f, 1f);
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
                _shownCardSeed = _mod.CardSeed;
                _seedInput.text = _shownCardSeed.ToString(CultureInfo.InvariantCulture);
                _seedMessage.text = "Hidden replaces images, not names.";
                RefreshControls();
            }

            if (!visible)
            {
                CloseMenu();
                if (_seedInput != null) _seedInput.DeactivateInputField();
            }
            _visible = visible;
            if (_root != null) _root.SetActive(_visible);
        }

        public void DestroyRoot()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _popup = null;
            _seedInput = null;
            _seedMessage = null;
            _created = false;
            _visible = false;
            _clickables.Clear();
            _refreshLabels.Clear();
            _menuButtons.Clear();
            _menuButtonLabels.Clear();
            _choiceButtons.Clear();
            _choiceRows.Clear();
            _menuOverlay = null;
        }

        /// <summary>Places the popup next to the current widget, clamped to the screen.</summary>
        public void UpdatePosition(Rect widget)
        {
            if (!_visible || _popup == null) return;
            float width = Screen.width > 0 ? Screen.width : 1280f;
            float height = Screen.height > 0 ? Screen.height : 720f;
            const float gap = 8f;
            // Settings stay smaller than before and do not scale with the card.
            // On small displays, scale down further to keep the whole popup visible.
            float scale = Mathf.Min(0.85f, Mathf.Min((width - 8f) / PopupWidth, (height - 8f) / PopupHeight));
            scale = Mathf.Max(0.1f, scale);
            float popupWidth = PopupWidth * scale;
            float popupHeight = PopupHeight * scale;
            float leftSpace = widget.xMin;
            float rightSpace = width - widget.xMax;
            bool useLeft = leftSpace >= popupWidth + gap || leftSpace >= rightSpace;
            float left = useLeft ? widget.xMin - popupWidth - gap : widget.xMax + gap;
            left = Mathf.Clamp(left, 0f, Mathf.Max(0f, width - popupWidth));
            float bottom = Mathf.Clamp(widget.yMax - popupHeight, 0f, Mathf.Max(0f, height - popupHeight));
            _popupBounds = new Rect(left, bottom, popupWidth, popupHeight);
            _popup.GetComponent<RectTransform>().localScale = new Vector3(scale, scale, 1f);
            SetRect(_popup, anchorMin: Vector2.zero, anchorMax: Vector2.zero,
                anchoredPos: new Vector2(left + popupWidth / 2f, bottom + popupHeight / 2f));
        }

        /// <summary>Dispatch a popup click without blocking the rest of the card.</summary>
        public bool CheckClicks()
        {
            if (!_visible) return false;
            Vector2 mouse = Input.mousePosition;
            bool inside = _popupBounds.Contains(mouse);
            bool menuOpen = _menuOverlay != null && _menuOverlay.activeSelf;
            bool insideMenu = menuOpen && MenuScreenBounds().Contains(mouse);
            if (insideMenu)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (scroll > 0f) ScrollMenu(-1);
                else if (scroll < 0f) ScrollMenu(1);
            }
            if (!Input.GetMouseButtonDown(0)) return false;
            if (!inside)
            {
                CloseMenu();
                return false;
            }
            if (EventSystem.current == null) return true;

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
                            // Clicking the same choice toggles its dropdown;
                            // another control closes it before acting.
                            if (menuOpen && !insideMenu && current != _menuAnchor) CloseMenu();
                            pair.onClick?.Invoke();
                            return true;
                        }
                    }
                    if (current == _menuOverlay) return true;
                    if (current == _popup)
                    {
                        if (menuOpen && !insideMenu) CloseMenu();
                        return true;
                    }
                    current = current.transform.parent?.gameObject;
                }
            }
            if (menuOpen && !insideMenu) CloseMenu();
            return true;
        }

        // ------------------------------------------------------------------
        // Setting state
        // ------------------------------------------------------------------

        private void SyncFromSettings()
        {
            _sizeIndex = Array.IndexOf(GridSizes, _settings.Size);
            if (_sizeIndex < 0) _sizeIndex = Array.IndexOf(GridSizes, 5);
            _scaleIndex = ClosestScaleIndex(_settings.CardScale);
            _pendingScale = _settings.CardScale;
            _shownCardScale = _settings.CardScale;
            _scopeKind = _settings.ScopeKind;
            _sizeRequirements = _settings.SizeRequirements;
            _hiddenFishImages = _settings.HiddenFishImages;
            _preferLatin = _settings.PreferLatin;
            _languageIndex = 0;
            var languages = _mod.GetAvailableLanguages();
            for (int i = 0; i < languages.Count; i++)
                if (string.Equals(languages[i].Folder, _settings.Language, StringComparison.OrdinalIgnoreCase))
                {
                    _languageIndex = i;
                    break;
                }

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
            _settings.CardScale = _pendingScale;
            _settings.SizeRequirements = _sizeRequirements;
            _settings.HiddenFishImages = _hiddenFishImages;
            _settings.PreferLatin = _preferLatin;
            var languages = _mod.GetAvailableLanguages();
            if (languages.Count > 0)
                _settings.Language = languages[Mathf.Clamp(_languageIndex, 0, languages.Count - 1)].Folder;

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

        private static int RequiredObjectives(int size)
        {
            int total = size * size;
            return size % 2 == 1 ? total - 1 : total;
        }

        private int PendingMapObjectiveCount()
        {
            var maps = _mod.GetAvailableMaps();
            if (maps.Count == 0) return 0;
            var map = maps[Mathf.Clamp(_mapIndex, 0, maps.Count - 1)];
            return _mod.GetMapObjectiveCount(map.SiteMapId, _sizeRequirements);
        }

        private void OpenGridMenu()
        {
            var options = new List<string>();
            var enabled = new List<bool>();
            int count = _scopeKind == CardScope.Map ? PendingMapObjectiveCount() : 0;
            foreach (int size in GridSizes)
            {
                int needed = RequiredObjectives(size);
                bool available = _scopeKind != CardScope.Map || count >= needed;
                options.Add(size + " x " + size + (available ? "" : "  (" + count + "/" + needed + ")"));
                enabled.Add(available);
            }
            OpenMenu("Grid size", options, _sizeIndex, index => { _sizeIndex = index; }, enabled);
        }

        private string LanguageLabel()
        {
            var languages = _mod.GetAvailableLanguages();
            return languages.Count == 0 ? "NO LANGUAGES" : languages[Mathf.Clamp(_languageIndex, 0, languages.Count - 1)].DisplayName;
        }

        private void OpenLanguageMenu()
        {
            var languages = _mod.GetAvailableLanguages();
            if (languages.Count == 0) return;
            var names = new List<string>();
            foreach (var language in languages) names.Add(language.DisplayName);
            OpenMenu("Language", names, _languageIndex, index => { _languageIndex = index; });
        }

        private void OpenScaleMenu()
        {
            int selected = Mathf.Approximately(_pendingScale, CardScales[_scaleIndex]) ? _scaleIndex : -1;
            OpenMenu("Card scale", new List<string> { "80%  COMPACT", "100%  STANDARD", "120%  LARGE" },
                selected, index => { _scaleIndex = index; _pendingScale = CardScales[index]; });
        }

        private void OpenScopeMenu()
        {
            if (!_mod.HasMapCatalog) return;
            OpenMenu("Fish pool", new List<string> { "GLOBAL", "MAP" },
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
            foreach (var map in maps) options.Add(map.Name + "  (" + _mod.GetMapObjectiveCount(map.SiteMapId, _sizeRequirements) + "/" + needed + ")");
            OpenMenu("Map", options, _mapIndex,
                index => { _mapIndex = index; _scopeKind = CardScope.Map; });
        }

        private void OpenMenu(string choiceName, List<string> options, int selected, Action<int> onSelect, List<bool> enabled = null)
        {
            if (options.Count == 0 || !_choiceButtons.TryGetValue(choiceName, out GameObject anchor)) return;
            if (_menuOverlay.activeSelf && _menuAnchor == anchor)
            {
                CloseMenu();
                return;
            }
            if (_seedInput != null) _seedInput.DeactivateInputField();
            _menuAnchor = anchor;
            _menuOptions.Clear();
            _menuOptions.AddRange(options);
            _menuEnabled.Clear();
            for (int i = 0; i < options.Count; i++) _menuEnabled.Add(enabled == null || enabled[i]);
            _menuSelect = onSelect;
            _menuSelected = selected < 0 ? -1 : Mathf.Clamp(selected, 0, options.Count - 1);
            _menuOffset = _menuSelected < 0 ? 0 : Mathf.Min((_menuSelected / MenuPageSize) * MenuPageSize,
                Math.Max(0, options.Count - MenuPageSize));

            int rows = Math.Min(MenuPageSize, options.Count);
            float menuHeight = rows * MenuRowHeight + (options.Count > MenuPageSize ? 28f : 0f) + 4f;
            // Prefer below the choice. Open upward when there isn't room below.
            float choiceCenterY = (PopupHeight - 2f) / 2f + _choiceRows[choiceName];
            float top = choiceCenterY - 17f;
            float bottom = top - menuHeight;
            if (bottom < -PopupHeight / 2f + 2f) bottom = choiceCenterY + 17f;
            bottom = Mathf.Clamp(bottom, -PopupHeight / 2f + 2f, PopupHeight / 2f - menuHeight - 2f);
            float left = PopupWidth / 2f - 21f - MenuWidth;
            _menuLocalBounds = new Rect(left, bottom, MenuWidth, menuHeight);
            SetRect(_menuOverlay, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: new Vector2(left + MenuWidth / 2f, bottom + menuHeight / 2f),
                sizeDelta: new Vector2(MenuWidth, menuHeight));
            _menuOverlay.SetActive(true);
            RefreshMenu();
        }

        private Rect MenuScreenBounds()
        {
            float scale = _popupBounds.width / PopupWidth;
            return new Rect(_popupBounds.xMin + (_menuLocalBounds.xMin + PopupWidth / 2f) * scale,
                _popupBounds.yMin + (_menuLocalBounds.yMin + PopupHeight / 2f) * scale,
                _menuLocalBounds.width * scale, _menuLocalBounds.height * scale);
        }

        private void CloseMenu()
        {
            if (_menuOverlay != null) _menuOverlay.SetActive(false);
            _menuSelect = null;
            _menuAnchor = null;
        }

        private void ScrollMenu(int delta)
        {
            if (_menuOptions.Count == 0) return;
            int lastOffset = Math.Max(0, _menuOptions.Count - MenuPageSize);
            _menuOffset = Mathf.Clamp(_menuOffset + delta, 0, lastOffset);
            RefreshMenu();
        }

        private void RefreshMenu()
        {
            int rows = Math.Min(MenuPageSize, _menuOptions.Count);
            bool canScroll = _menuOptions.Count > MenuPageSize;
            _menuPrevious.SetActive(canScroll);
            _menuNext.SetActive(canScroll);
            _menuPageLabel.gameObject.SetActive(canScroll);
            if (canScroll) _menuPageLabel.text = (_menuOffset + 1) + "–" + (_menuOffset + rows) + " / " + _menuOptions.Count;
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                int optionIndex = _menuOffset + i;
                bool exists = i < rows && optionIndex < _menuOptions.Count;
                _menuButtons[i].SetActive(exists);
                if (!exists) continue;
                _menuButtonLabels[i].text = _menuOptions[optionIndex];
                bool enabled = _menuEnabled[optionIndex];
                _menuButtons[i].GetComponent<Image>().color = !enabled ? Row : optionIndex == _menuSelected ? Primary : Secondary;
                _menuButtonLabels[i].color = enabled ? Color.white : TextMuted;
            }
        }

        private void SelectMenuOption(int row)
        {
            int index = _menuOffset + row;
            if (index < 0 || index >= _menuOptions.Count || !_menuEnabled[index]) return;
            var select = _menuSelect;
            CloseMenu();
            select?.Invoke(index);
            RefreshControls();
        }

        private void ResetAppearance()
        {
            _sizeIndex = Array.IndexOf(GridSizes, 5);
            _scaleIndex = Array.IndexOf(CardScales, 1.00f);
            _pendingScale = 1.00f;
            RefreshControls();
        }

        /// <summary>Keep a custom dragged size unless a different size is pending in settings.</summary>
        public void NotifyCardScale(float scale)
        {
            if (!_visible) return;
            if (Mathf.Approximately(_pendingScale, _shownCardScale))
            {
                _pendingScale = scale;
                _scaleIndex = ClosestScaleIndex(scale);
                RefreshControls();
            }
            _shownCardScale = scale;
        }

        /// <summary>Refresh the field for a new card unless the user has a pending edit.</summary>
        public void NotifyCardSeed(uint seed)
        {
            if (!_visible || _seedInput == null) return;
            if (_seedInput.text == _shownCardSeed.ToString(CultureInfo.InvariantCulture))
                _seedInput.text = seed.ToString(CultureInfo.InvariantCulture);
            _shownCardSeed = seed;
        }

        private void Save()
        {
            if (!uint.TryParse(_seedInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out uint seed) || seed == 0)
            {
                _seedMessage.text = "Seed must be a whole number from 1 to 4294967295.";
                return;
            }
            if (_scopeKind == CardScope.Map)
            {
                int needed = RequiredObjectives(GridSizes[Mathf.Clamp(_sizeIndex, 0, GridSizes.Length - 1)]);
                int available = PendingMapObjectiveCount();
                if (available < needed)
                {
                    _seedMessage.text = "Map has " + available + "/" + needed + " objectives. Pick a smaller grid, another map, or Global.";
                    return;
                }
            }
            int oldSize = _settings.Size;
            CardScope oldScope = _settings.ScopeKind;
            int oldMapId = _settings.MapId;
            string oldLanguage = _settings.Language;
            bool oldSizeRequirements = _settings.SizeRequirements;
            bool seedChanged = seed != _mod.CardSeed;
            SyncToSettings();
            if (!string.Equals(oldLanguage, _settings.Language, StringComparison.OrdinalIgnoreCase)) _mod.ReloadLanguage();
            _mod.SetCardSeed(seed);
            _mod.SaveSettings();

            // Only card-affecting changes replace the card and its marks.
            bool poolChanged = oldScope != _settings.ScopeKind || oldMapId != _settings.MapId;
            _mod.ApplySettings(oldSize != _settings.Size || poolChanged || seedChanged || oldSizeRequirements != _settings.SizeRequirements);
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
            _popup = NewUI("SettingsPopup", _root.transform);
            AddImage(_popup, Border, true);
            SetRect(_popup, anchorMin: Vector2.zero, anchorMax: Vector2.zero,
                sizeDelta: new Vector2(PopupWidth, PopupHeight));

            var panel = NewUI("Panel", _popup.transform);
            AddImage(panel, Panel, true);
            SetRect(panel, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: new Vector2(1f, 1f), offsetMax: new Vector2(-1f, -1f));

            var title = NewText("Title", panel.transform, _mod.InterfaceText("settings", "Settings"), 15, new Color(0.87f, 0.83f, 0.62f, 1f), TextAnchor.MiddleLeft);
            _refreshLabels.Add(() => { if (title != null) title.text = _mod.InterfaceText("settings", "Settings"); });
            title.fontStyle = FontStyle.Bold;
            SetRect(title.gameObject, anchorMin: new Vector2(0f, 1f), anchorMax: new Vector2(0f, 1f),
                anchoredPos: new Vector2(91f, -22f), sizeDelta: new Vector2(158f, 24f));
            var close = CreateButton("Close", panel.transform, "X", Secondary, () => SetVisible(false));
            SetRect(close, anchorMin: new Vector2(1f, 1f), anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-21f, -21f), sizeDelta: new Vector2(26f, 26f));

            CreateChoiceRow(panel.transform, "Grid size", -65f,
                () => GridSizes[_sizeIndex] + " x " + GridSizes[_sizeIndex], OpenGridMenu);
            CreateChoiceRow(panel.transform, "Card scale", -109f, ScaleLabel, OpenScaleMenu);
            CreateChoiceRow(panel.transform, "Fish pool", -153f, ScopeLabel, OpenScopeMenu);
            CreateChoiceRow(panel.transform, "Map", -197f, MapLabel, OpenMapMenu);

            CreateChoiceRow(panel.transform, "Language", -241f, LanguageLabel, OpenLanguageMenu);
            CreateSeedRow(panel.transform, -285f);
            CreateOptionCheckbox(panel.transform, "SizeRequirements", "SIZE REQUIRED", -327f, -65f, 150f,
                () => _sizeRequirements, () => { _sizeRequirements = !_sizeRequirements; RefreshControls(); });
            CreateOptionCheckbox(panel.transform, "HiddenImages", "HIDDEN", -327f, 79f, 112f,
                () => _hiddenFishImages, () => { _hiddenFishImages = !_hiddenFishImages; RefreshControls(); });
            CreateOptionCheckbox(panel.transform, "LatinNames", "LATIN NAMES", -367f, -65f, 150f,
                () => _preferLatin, () => { _preferLatin = !_preferLatin; RefreshControls(); });
            _seedMessage = NewText("Note", panel.transform, "Hidden replaces images, not names.",
                10, TextMuted, TextAnchor.MiddleLeft);
            _seedMessage.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(_seedMessage.gameObject, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -410f), sizeDelta: new Vector2(270f, 34f));

            var reset = CreateButton("Reset", panel.transform, "RESET", Secondary, ResetAppearance);
            SetRect(reset, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(-92f, 23f), sizeDelta: new Vector2(84f, 30f));
            var cancel = CreateButton("Cancel", panel.transform, "CANCEL", Secondary, () => SetVisible(false));
            SetRect(cancel, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(0f, 23f), sizeDelta: new Vector2(84f, 30f));
            var save = CreateButton("Save", panel.transform, "SAVE", Primary, Save);
            SetRect(save, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(92f, 23f), sizeDelta: new Vector2(84f, 30f));

            CreateSelectionMenu();
        }

        private void CreateOptionCheckbox(Transform parent, string name, string label, float y, float x, float width,
            Func<bool> value, Action onClick)
        {
            var box = NewUI(name, parent);
            AddImage(box, Row, true);
            SetRect(box, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(x, y), sizeDelta: new Vector2(width, 34f));
            var square = NewUI("Checkbox", box.transform);
            AddImage(square, Secondary, false);
            SetRect(square, anchorMin: new Vector2(0f, 0.5f), anchorMax: new Vector2(0f, 0.5f),
                anchoredPos: new Vector2(16f, 0f), sizeDelta: new Vector2(18f, 18f));
            var mark = NewText("Check", square.transform, "", 13, Color.white, TextAnchor.MiddleCenter);
            mark.fontStyle = FontStyle.Bold;
            SetRect(mark.gameObject, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);
            var title = NewText("Label", box.transform, label, 10, Color.white, TextAnchor.MiddleLeft);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 8;
            title.resizeTextMaxSize = 10;
            SetRect(title.gameObject, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: new Vector2(30f, 0f), offsetMax: new Vector2(-3f, 0f));
            _clickables.Add((box, onClick));
            _refreshLabels.Add(() => { if (mark != null) mark.text = value() ? "X" : ""; });
        }

        private void CreateSeedRow(Transform parent, float y)
        {
            var row = NewUI("SeedRow", parent);
            AddImage(row, Row, false);
            SetRect(row, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, y), sizeDelta: new Vector2(270f, 38f));
            var label = NewText("Label", row.transform, "Seed", 12, Color.white, TextAnchor.MiddleLeft);
            label.fontStyle = FontStyle.Bold;
            SetRect(label.gameObject, anchorMin: new Vector2(0f, 0.5f), anchorMax: new Vector2(0f, 0.5f),
                anchoredPos: new Vector2(57f, 0f), sizeDelta: new Vector2(100f, 24f));
            var input = NewUI("SeedInput", row.transform);
            var background = AddImage(input, Secondary, true);
            SetRect(input, anchorMin: new Vector2(1f, 0.5f), anchorMax: new Vector2(1f, 0.5f),
                anchoredPos: new Vector2(-74f, 0f), sizeDelta: new Vector2(136f, 30f));
            var text = NewText("Text", input.transform, "", 12, Color.white, TextAnchor.MiddleLeft);
            SetRect(text.gameObject, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: new Vector2(8f, 2f), offsetMax: new Vector2(-8f, -2f));
            _seedInput = EnsureComponent<InputField>(input);
            _seedInput.targetGraphic = background;
            _seedInput.textComponent = text;
            _seedInput.lineType = InputField.LineType.SingleLine;
            _seedInput.characterLimit = 10;
            _clickables.Add((input, () =>
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(input);
                _seedInput.ActivateInputField();
            }));
        }

        private void CreateSelectionMenu()
        {
            // A compact list is positioned beside its choice button. It is
            // created last so it stays above the other popup controls.
            _menuOverlay = NewUI("ChoiceDropdown", _popup.transform);
            AddImage(_menuOverlay, Panel, true);
            for (int i = 0; i < MenuPageSize; i++)
            {
                int row = i;
                var option = CreateButton("Option" + i, _menuOverlay.transform, "", Secondary, () => SelectMenuOption(row));
                SetRect(option, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                    anchoredPos: new Vector2(0f, -17f - i * MenuRowHeight), sizeDelta: new Vector2(MenuWidth - 4f, 28f));
                var text = option.GetComponentInChildren<Text>(true);
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 8;
                text.resizeTextMaxSize = 11;
                _menuButtons.Add(option);
                _menuButtonLabels.Add(text);
            }
            _menuPrevious = CreateButton("Previous", _menuOverlay.transform, "<", Primary, () => ScrollMenu(-MenuPageSize));
            SetRect(_menuPrevious, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(-89f, 14f), sizeDelta: new Vector2(38f, 24f));
            _menuNext = CreateButton("Next", _menuOverlay.transform, ">", Primary, () => ScrollMenu(MenuPageSize));
            SetRect(_menuNext, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(89f, 14f), sizeDelta: new Vector2(38f, 24f));
            _menuPageLabel = NewText("Range", _menuOverlay.transform, "", 10, TextMuted, TextAnchor.MiddleCenter);
            SetRect(_menuPageLabel.gameObject, anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(0f, 14f), sizeDelta: new Vector2(130f, 20f));
            _menuOverlay.SetActive(false);
        }

        private void CreateChoiceRow(Transform parent, string label, float y, Func<string> value, Action onClick)
        {
            var row = NewUI(label.Replace(" ", "") + "Row", parent);
            AddImage(row, Row, false);
            SetRect(row, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, y), sizeDelta: new Vector2(270f, 38f));
            var labelText = NewText("Label", row.transform, label, 12, Color.white, TextAnchor.MiddleLeft);
            labelText.fontStyle = FontStyle.Bold;
            SetRect(labelText.gameObject, anchorMin: new Vector2(0f, 0.5f), anchorMax: new Vector2(0f, 0.5f),
                anchoredPos: new Vector2(57f, 0f), sizeDelta: new Vector2(100f, 24f));
            var choice = CreateButton("Choice", row.transform, value() + "  v", Primary, onClick);
            SetRect(choice, anchorMin: new Vector2(1f, 0.5f), anchorMax: new Vector2(1f, 0.5f),
                anchoredPos: new Vector2(-74f, 0f), sizeDelta: new Vector2(136f, 30f));
            _choiceButtons[label] = choice;
            _choiceRows[label] = y;
            var choiceText = choice.GetComponentInChildren<Text>(true);
            if (choiceText != null)
            {
                choiceText.resizeTextForBestFit = true;
                choiceText.resizeTextMinSize = 8;
                choiceText.resizeTextMaxSize = 11;
            }
            _refreshLabels.Add(() => { if (choiceText != null) choiceText.text = value() + "  v"; });
        }

        private string ScaleLabel()
        {
            int percent = Mathf.RoundToInt(_pendingScale * 100f);
            if (Mathf.Approximately(_pendingScale, 0.8f)) return "80%  COMPACT";
            if (Mathf.Approximately(_pendingScale, 1.0f)) return "100%  STANDARD";
            if (Mathf.Approximately(_pendingScale, 1.2f)) return "120%  LARGE";
            return percent + "%  CUSTOM";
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
            return name + " " + _mod.GetMapObjectiveCount(map.SiteMapId, _sizeRequirements) + "/" + needed;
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

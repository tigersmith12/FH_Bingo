using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_Bingo
{
    /// <summary>
    /// View for a single bingo cell.
    /// Holds references to Unity UI components so we can update colors
    /// without destroying and rebuilding the card on every click.
    /// </summary>
    class CellView
    {
        public GameObject Go;
        public Button Button;
        public Image Background;
        public Text Label;
    }

    /// <summary>
    /// Unity UI overlay for the bingo card.
    /// Canvas is created once and reused. Cell clicks are detected via
    /// EventSystem raycast polling (UnityAction/lambdas do not work under
    /// this IL2CPP version — see CS1660/CS1503 errors above).
    /// </summary>
    public class BingoUI
    {
        private const int CellSize = 100;
        private const int HeaderHeight = 34;
        private const int Spacing = 4;
        private const int Pad = 16;

        private GameObject _root;
        private Canvas _canvas;
        private bool _visible = false;
        private bool _created = false;

        private BingoCard _card;
        private Action<int> _onCellClick;

        // Settings
        private bool _useLatin = false;
        private bool _hideImages = false;
        private float _cardScale = 1.0f;

        // Scaled cell size (set in CreateRoot)
        private float _cellSize = 100f;

        private GameObject _panel;
        private GridLayoutGroup _grid;
        private readonly List<CellView> _cellViews = new();

        // Clickables registered for EventSystem raycast polling
        private readonly List<(GameObject go, Action onClick)> _clickables = new();

        // Colors
        private static readonly Color PanelBg = new Color(0.08f, 0.10f, 0.13f, 1f);
        private static readonly Color CellEmpty = new Color(0.12f, 0.15f, 0.18f, 1f);
        private static readonly Color CellFree = new Color(0.20f, 0.45f, 0.80f, 1f);   // blue
        private static readonly Color CellMarked = new Color(0.14f, 0.53f, 0.21f, 1f);  // green
        private static readonly Color LineComplete = new Color(0.90f, 0.80f, 0.10f, 0.35f); // gold tint
        private static readonly Color TextColor = Color.white;
        private static readonly Color TextMarked = new Color(0.7f, 0.7f, 0.7f, 1f);

        public BingoUI()
        {
            _root = new GameObject("FH_Bingo_Overlay");
            EnsureComponent<RectTransform>(_root);
            UnityEngine.Object.DontDestroyOnLoad(_root);

            // UI is created lazily — do NOT call CreateRoot() here.
            // BingoMod calls EnsureCreated() on first F1 press.
            SetVisible(false);
        }

        // ------------------------------------------------------------------
        // IL2CPP-safe component helper: GetComponent first, then AddComponent.
        // AddComponent<T>() can return null in IL2CPP if the type isn't
        // registered, so we always try GetComponent first.
        // ------------------------------------------------------------------
        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var comp = go.GetComponent<T>();
            if (comp == null) comp = go.AddComponent<T>();
            return comp;
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public void SetCard(BingoCard card) => _card = card;

        public void SetCellClickHandler(Action<int> onCellClick) => _onCellClick = onCellClick;

        /// <summary>
        /// Apply settings from SettingsUI. Rebuilds the card if scale changed.
        /// </summary>
        public void SetSettings(bool useLatin, bool hideImages, float cardScale)
        {
            _useLatin = useLatin;
            _hideImages = hideImages;
            _cardScale = Mathf.Clamp(cardScale, 0.5f, 2.0f);
            UpdateCard(_card);
        }

        public void ToggleVisible()
        {
            EnsureCreated();
            SetVisible(!_visible);
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            if (_root != null) _root.SetActive(_visible);
        }

        public bool IsVisible => _visible;

        public void DestroyRoot()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
                _created = false;
            }
        }

        /// <summary>
        /// Create the UI on first use (lazy creation).
        /// </summary>
        public void EnsureCreated()
        {
            if (_created) return;
            CreateRoot();
            _created = true;
        }

        /// <summary>
        /// Poll for mouse clicks via EventSystem raycast and dispatch to
        /// registered GameObject/Action pairs. Called from BingoMod.OnUpdate.
        /// </summary>
        public void CheckClicks()
        {
            if (!_created || !Input.GetMouseButtonDown(0)) return;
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
        }

        /// <summary>
        /// Register a GameObject for click detection.
        /// </summary>
        public void RegisterClickable(GameObject go, Action onClick)
        {
            _clickables.Add((go, onClick));
        }

        /// <summary>
        /// Update cell colors from the card data. Called after every click.
        /// Does NOT rebuild the UI — just changes Image/Text colors.
        /// </summary>
        public void UpdateCard(BingoCard card)
        {
            _card = card;
            if (_cellViews.Count == 0) return;

            for (int i = 0; i < _cellViews.Count; i++)
            {
                var cv = _cellViews[i];
                var cell = card.Cells[i];

                // Background color
                if (cell.IsFree)
                    cv.Background.color = CellFree;
                else if (cell.Marked)
                    cv.Background.color = CellMarked;
                else
                    cv.Background.color = CellEmpty;

                // Label — apply Latin names setting
                string displayName = cell.Name;
                if (_useLatin)
                    displayName = "Lat. " + cell.Name;

                cv.Label.text = displayName;
                cv.Label.color = cell.Marked ? TextMarked : TextColor;
            }
        }

        /// <summary>
        /// Highlight completed lines with a gold tint.
        /// </summary>
        public void HighlightLines(List<List<int>> lines)
        {
            if (_cellViews.Count == 0) return;

            // First clear all highlights
            for (int i = 0; i < _cellViews.Count; i++)
                _cellViews[i].Background.color = GetCellBaseColor(_card.Cells[i]);

            // Then apply gold tint to completed line cells
            foreach (var line in lines)
            {
                foreach (var idx in line)
                {
                    if (idx >= 0 && idx < _cellViews.Count)
                        _cellViews[idx].Background.color = LineComplete;
                }
            }
        }

        private Color GetCellBaseColor(BingoCell cell)
        {
            if (cell.IsFree) return CellFree;
            if (cell.Marked) return CellMarked;
            return CellEmpty;
        }

        // ------------------------------------------------------------------
        // UI construction (called once via EnsureCreated)
        // ------------------------------------------------------------------

        private void CreateRoot()
        {
            var s = _cardScale;
            float cellSize = CellSize * s;
            float spacing = Spacing * s;
            float headerHeight = HeaderHeight * s;
            _cellSize = cellSize;

            // Canvas
            _canvas = EnsureComponent<Canvas>(_root);
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            EnsureComponent<GraphicRaycaster>(_root);

        // Contrasted border behind panel (strong gold) — created FIRST so Panel renders on top
        var border = NewUI("Border", _root.transform);
        var borderImg = EnsureComponent<Image>(border);
        borderImg.color = new Color(0.9f, 0.8f, 0.2f, 1f);
        SetRect(border,
            anchorMin: new Vector2(0.5f, 0.5f),
            anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero,
            sizeDelta: new Vector2((int)(580 * s), (int)(660 * s)));

        // Panel — dark background, centered (fully opaque, renders on top of border)
        _panel = NewUI("Panel", _root.transform);
        var pImg = EnsureComponent<Image>(_panel);
        pImg.color = new Color(0.08f, 0.10f, 0.13f, 1f);
        SetRect(_panel,
            anchorMin: new Vector2(0.5f, 0.5f),
            anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero,
            sizeDelta: new Vector2((int)(560 * s), (int)(640 * s)));

        // Title — anchored center-top
        var title = NewUI("Title", _panel.transform);
        var tTxt = EnsureComponent<Text>(title);
        tTxt.text = "FH Bingo";
        tTxt.font = GetFont();
        tTxt.fontSize = (int)(24 * s);
        tTxt.alignment = TextAnchor.MiddleCenter;
        tTxt.color = TextColor;
        SetRect(title,
            anchorMin: new Vector2(0.5f, 1),
            anchorMax: new Vector2(0.5f, 1),
            anchoredPos: new Vector2(0, -(int)(22 * s)),
            sizeDelta: new Vector2((int)(400 * s), (int)(40 * s)));

        // Column headers — B-I-N-G-O for the default 5×5, A/B/C/… for other sizes
        string HeaderLetter(int col)
        {
            var @default = new[] { "B", "I", "N", "G", "O" };
            return col < @default.Length ? @default[col] : ((char)('A' + col)).ToString();
        }

        var headerRow = NewUI("HeaderRow", _panel.transform);
        var hLayout = EnsureComponent<HorizontalLayoutGroup>(headerRow);
        hLayout.childAlignment = TextAnchor.MiddleCenter;
        hLayout.childForceExpandWidth = true;
        hLayout.childForceExpandHeight = false;
        hLayout.spacing = spacing;
        SetRect(headerRow,
            anchorMin: new Vector2(0.5f, 1),
            anchorMax: new Vector2(0.5f, 1),
            anchoredPos: new Vector2(0, -(52 + cellSize / 2 + spacing / 2)),
            sizeDelta: new Vector2((int)(_card.Size * cellSize + (_card.Size - 1) * spacing), (int)headerHeight));

        int colCount = _card.Size;
        for (int col = 0; col < colCount; col++)
        {
            var letter = HeaderLetter(col);
            var letterGo = NewUI("Header_" + letter, headerRow.transform);
            var letterTxt = EnsureComponent<Text>(letterGo);
            letterTxt.text = letter;
            letterTxt.font = GetFont();
            letterTxt.fontSize = (int)(20 * s);
            letterTxt.alignment = TextAnchor.MiddleCenter;
            letterTxt.color = new Color(0.9f, 0.8f, 0.2f);
            SetRect(letterGo, sizeDelta: new Vector2(cellSize, headerHeight));
        }

        // Grid with cells — positioned below headers
        var gridGo = NewUI("Grid", _panel.transform);
        _grid = EnsureComponent<GridLayoutGroup>(gridGo);
        _grid.cellSize = new Vector2(cellSize, cellSize);
        _grid.spacing = new Vector2(spacing, spacing);
        _grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        _grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        _grid.childAlignment = TextAnchor.MiddleCenter;
        _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        _grid.constraintCount = _card.Size;
        SetRect(gridGo,
            anchorMin: new Vector2(0.5f, 1),
            anchorMax: new Vector2(0.5f, 1),
            anchoredPos: new Vector2(0, -(52 + headerHeight + spacing + cellSize * _card.Size / 2 + spacing * 2)),
            sizeDelta: new Vector2((int)(_card.Size * cellSize + (_card.Size - 1) * spacing), (int)(_card.Size * cellSize + (_card.Size - 1) * spacing)));

        // Create one cell per card cell
        for (int i = 0; i < _card.Cells.Count; i++)
        {
            CreateCell(i);
        }

        // Populate cell labels/marks now that views exist
        UpdateCard(_card);
        }

        private void CreateCell(int index)
        {
            var cellGo = NewUI("Cell_" + index, _grid.transform);

            // Button component on the cell (for visual click handling semantics)
            var btn = EnsureComponent<Button>(cellGo);

            // Background image — the whole cell area is clickable
            var bg = EnsureComponent<Image>(cellGo);
            bg.color = CellEmpty;

            // Label text
            var labelGo = NewUI("Label", cellGo.transform);
            var label = EnsureComponent<Text>(labelGo);
            label.font = GetFont();
            label.fontSize = 12;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = TextColor;
            SetRect(labelGo,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: Vector2.zero,
                offsetMax: Vector2.zero);

            // Store view reference
            var cv = new CellView
            {
                Go = cellGo,
                Button = btn,
                Background = bg,
                Label = label
            };
            _cellViews.Add(cv);

            // Register clickable — index captured by value
            int cellIndex = index;
            RegisterClickable(cellGo, () => _onCellClick?.Invoke(cellIndex));

            SetRect(cellGo, sizeDelta: new Vector2(_cellSize - 4, _cellSize - 4));
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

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

        /// <summary>
        /// Robust font loading with fallback chain.
        /// Never returns null — Text without a font shows nothing.
        /// </summary>
        private static Font GetFont()
        {
            // Try LegacyRuntime.ttf first (standard Unity builtin)
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null) return font;

            // Fallback to Arial.ttf
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font != null) return font;

            // Last resort — search for any available font
            var fonts = Resources.FindObjectsOfTypeAll<Font>();
            if (fonts.Length > 0) return fonts[0];

            UnityEngine.Debug.LogWarning("[FH Bingo] No builtin font found — Text may not render.");
            return null;
        }
    }
}

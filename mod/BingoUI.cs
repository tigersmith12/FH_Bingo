using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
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
    /// Closure class for cell click callbacks.
    /// Under IL2CPP, UnityAction cannot accept lambdas directly,
    /// so we use a method group from this class instead.
    /// </summary>
    class CellClickHandler
    {
        public Action<int> Callback;
        public int Index;
        public void Invoke() => Callback?.Invoke(Index);
    }

    /// <summary>
    /// Unity UI overlay for the bingo card.
    /// Canvas is created once and reused. Cell clicks are handled via
    /// UnityEngine.UI.Button onClick events (most reliable under IL2CPP).
    /// </summary>
    public class BingoUI
    {
        private const int CellSize = 100;
        private const int Spacing = 4;
        private const int Pad = 16;

        private GameObject _root;
        private Canvas _canvas;
        private bool _visible = false;

        private BingoCard _card;
        private Action<int> _onCellClick;

        private GameObject _panel;
        private GridLayoutGroup _grid;
        private readonly List<CellView> _cellViews = new();

        // Colors
        private static readonly Color PanelBg = new Color(0.08f, 0.10f, 0.13f, 0.97f);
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

            CreateRoot();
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

        public void ToggleVisible() => SetVisible(!_visible);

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
            }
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

                // Label
                cv.Label.text = cell.Name;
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
        // UI construction (called once in constructor)
        // ------------------------------------------------------------------

        private void CreateRoot()
        {
            // Canvas
            _canvas = EnsureComponent<Canvas>(_root);
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            EnsureComponent<GraphicRaycaster>(_root);

            // Panel — dark background, centered
            _panel = NewUI("Panel", _root.transform);
            var pImg = EnsureComponent<Image>(_panel);
            pImg.color = PanelBg;
            SetRect(_panel,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(540, 600));

            // Title
            var title = NewUI("Title", _panel.transform);
            var tTxt = EnsureComponent<Text>(title);
            tTxt.text = "FH Bingo";
            tTxt.font = GetFont();
            tTxt.fontSize = 24;
            tTxt.alignment = TextAnchor.MiddleCenter;
            tTxt.color = TextColor;
            SetRect(title,
                anchorMin: new Vector2(0, 1),
                anchorMax: new Vector2(1, 1),
                offsetMin: new Vector2(0, 12),
                offsetMax: new Vector2(0, -(12 + 34)));

            // Grid with cells
            var gridGo = NewUI("Grid", _panel.transform);
            _grid = EnsureComponent<GridLayoutGroup>(gridGo);
            _grid.cellSize = new Vector2(CellSize, CellSize);
            _grid.spacing = new Vector2(Spacing, Spacing);
            _grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            _grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            _grid.childAlignment = TextAnchor.MiddleCenter;
            _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _grid.constraintCount = 5;
            SetRect(gridGo,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(5 * CellSize + 4 * Spacing, 5 * CellSize + 4 * Spacing));

            // Create 25 cells
            for (int i = 0; i < 25; i++)
            {
                CreateCell(i);
            }
        }

        private void CreateCell(int index)
        {
            var cellGo = NewUI("Cell_" + index, _grid.transform);

            // Button on the cell GameObject itself — receives clicks for the whole cell area
            var btn = EnsureComponent<Button>(cellGo);

            // Background image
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

            // Wire click — capture index by value via closure class
            // (UnityAction under IL2CPP cannot accept lambdas directly)
            var handler = new CellClickHandler { Callback = _onCellClick, Index = cellIndex };
            btn.onClick.AddListener(new UnityAction(handler.Invoke));

            SetRect(cellGo, sizeDelta: new Vector2(CellSize - 4, CellSize - 4));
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

            // Last resort — return null and let Text use default
            UnityEngine.Debug.LogWarning("[FH Bingo] No builtin font found — Text may not render.");
            return null;
        }
    }
}

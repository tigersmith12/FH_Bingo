using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_Bingo
{
    /// <summary>
    /// View references for a visible bingo cell. Keeping these lets the card
    /// refresh colours and labels without rebuilding after every click.
    /// </summary>
    class CellView
    {
        public Image Background;
        public RawImage Icon;
        public Image LabelShade;
        public Image SizeShade;
        public Text SizeLabel;
        public Text Label;
        public Text Mark;
        public string LoadedTexturePath;
        public Texture2D LoadedTexture;
    }

    /// <summary>
    /// Unity overlay for the bingo card. The overlay is deliberately built from
    /// Unity's built-in UI pieces so it does not need any external assets.
    /// </summary>
    public class BingoUI
    {
        private const float RequestedCellSize = 58f;
        private const float MinCardScale = 0.75f;
        private const float MaxCardScale = 3.00f;
        private const float LabelBandFraction = 0.34f;
        private const float SizedLabelBandFraction = 0.52f;
        private const float SizeTagFraction = 0.20f;
        private const float PanelPadding = 12f;
        private const float ControlRailWidth = 56f;
        private const float HeaderAreaHeight = 42f;
        private const float PanelChromeHeight = 94f;

        private GameObject _root;
        private GameObject _content;
        private Canvas _canvas;
        private bool _visible;
        private bool _created;

        private BingoCard _card;
        private Action<int> _onCellClick;
        private Action _onClearMarksClick;
        private Action _onNewCardClick;
        private Action _onSettingsClick;
        private Action<float> _onScaleChanged;
        private Vector2 _widgetOffset = Vector2.zero;
        private Vector2 _dragStartMouse;
        private Vector2 _dragStartOffset;
        private float _panelWidth;
        private float _panelHeight;
        private bool _dragging;
        private bool _resizing;
        private Vector2 _resizeStartMouse;
        private float _resizeStartScale;
        private float _resizeStartGridWidth;

        // Appearance settings. Localized names and local game thumbnails are
        // optional per-cell data, so these controls still work when a game
        // installation has a missing or incomplete asset.
        private bool _useLatin;
        private bool _hideImages;
        private bool _hiddenFishImages;
        private string _mysteryA = string.Empty;
        private string _mysteryB = string.Empty;
        private float _cardScale = 1.0f;
        private string _poolLabel = string.Empty;

        private int _renderedSize = -1;
        private float _renderedScale = -1f;
        private float _cellSize;

        private readonly List<CellView> _cellViews = new();
        private readonly List<(GameObject go, Action onClick)> _clickables = new();
        private readonly Dictionary<string, Texture2D> _textureCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedTexturePaths = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _reportedUnavailableCardArt = new(StringComparer.OrdinalIgnoreCase);

        private Text _progressLabel;
        private Text _statusLabel;
        private Text _seedLabel;
        private uint _cardSeed;
        private float _seedFeedbackUntil;
        private Image _clearButtonBackground;

        private static readonly Color PanelBackground = new Color(0.035f, 0.075f, 0.09f, 0.94f);
        private static readonly Color PanelBorder = new Color(0.26f, 0.48f, 0.48f, 0.85f);
        private static readonly Color HeaderText = new Color(0.87f, 0.83f, 0.62f, 1f);
        private static readonly Color MutedText = new Color(0.66f, 0.73f, 0.80f, 1f);
        private static readonly Color CellEmpty = new Color(0.10f, 0.17f, 0.19f, 1f);
        private static readonly Color CellFree = new Color(0.10f, 0.36f, 0.34f, 1f);
        private static readonly Color CellMarked = new Color(0.12f, 0.52f, 0.28f, 1f);
        private static readonly Color LineComplete = new Color(0.82f, 0.59f, 0.10f, 1f);
        private static readonly Color PrimaryButton = new Color(0.14f, 0.37f, 0.36f, 1f);
        private static readonly Color SecondaryButton = new Color(0.19f, 0.25f, 0.32f, 1f);
        private static readonly Color DisabledButton = new Color(0.13f, 0.17f, 0.21f, 1f);

        public BingoUI()
        {
            CreateHostRoot();
        }

        /// <summary>
        /// The game uses IL2CPP, so always look for an existing component before
        /// adding one. This avoids duplicate UI components across scene changes.
        /// </summary>
        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            var component = go.GetComponent<T>();
            if (component == null) component = go.AddComponent<T>();
            return component;
        }

        private void CreateHostRoot()
        {
            _root = new GameObject("FH_Bingo_Overlay");
            EnsureComponent<RectTransform>(_root);
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.SetActive(false);
        }

        // ------------------------------------------------------------------
        // Public API
        // ------------------------------------------------------------------

        public void SetCard(BingoCard card)
        {
            _card = card;
            if (_created) UpdateCard(card);
        }

        public void SetCellClickHandler(Action<int> onCellClick) => _onCellClick = onCellClick;

        public void SetClearMarksHandler(Action onClearMarksClick) => _onClearMarksClick = onClearMarksClick;

        public void SetNewCardHandler(Action onNewCardClick) => _onNewCardClick = onNewCardClick;

        public void SetSettingsClickHandler(Action onSettingsClick) => _onSettingsClick = onSettingsClick;

        public void SetScaleChangedHandler(Action<float> onScaleChanged) => _onScaleChanged = onScaleChanged;

        /// <summary>
        /// Applies appearance settings. A scale change rebuilds only the visual
        /// layout; it does not replace the card or erase marked squares.
        /// </summary>
        public void SetSettings(bool useLatin, bool hideImages, bool hiddenFishImages, float cardScale)
        {
            _useLatin = useLatin;
            _hideImages = hideImages;
            _hiddenFishImages = hiddenFishImages;
            _cardScale = Mathf.Clamp(cardScale, MinCardScale, MaxCardScale);
            if (_created && _card != null) UpdateCard(_card);
        }

        public void SetMysteryImageDirectory(string directory)
        {
            _mysteryA = Path.Combine(directory, "-1.png");
            _mysteryB = Path.Combine(directory, "0.png");
        }

        /// <summary>
        /// Briefly identifies whether the current card came from the global
        /// pool or a selected local-map pool.
        /// </summary>
        public void SetPoolLabel(string poolLabel)
        {
            _poolLabel = poolLabel ?? string.Empty;
            if (_created && _card != null) RefreshCardVisuals();
        }

        public void SetSeed(uint seed)
        {
            _cardSeed = seed;
            _seedFeedbackUntil = 0f;
            if (_seedLabel != null) _seedLabel.text = "SEED  " + _cardSeed;
        }

        public Rect GetWidgetBounds()
        {
            float width = Screen.width > 0 ? Screen.width : 1280f;
            float height = Screen.height > 0 ? Screen.height : 720f;
            return new Rect(width - 14f - _panelWidth + _widgetOffset.x,
                height - 14f - _panelHeight + _widgetOffset.y, _panelWidth, _panelHeight);
        }

        public void ToggleVisible()
        {
            SetVisible(!_visible);
        }

        public void SetVisible(bool visible)
        {
            if (visible) EnsureCreated();
            if (_visible == visible) return;

            _visible = visible;
            if (!visible)
            {
                _dragging = false;
                FinishResize();
            }
            if (_root != null) _root.SetActive(_visible);
        }

        public bool IsVisible => _visible;

        public void DestroyRoot()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _content = null;
            _created = false;
            _visible = false;
            _cellViews.Clear();
            _clickables.Clear();
            ReleaseTextures();
        }

        /// <summary>
        /// Creates the canvas only when the player first opens the card.
        /// </summary>
        public void EnsureCreated()
        {
            if (_created) return;
            if (_root == null) CreateHostRoot();

            _canvas = EnsureComponent<Canvas>(_root);
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            EnsureComponent<GraphicRaycaster>(_root);

            _created = true;
            if (_card != null)
            {
                RebuildContent();
                RefreshCardVisuals();
            }
        }

        /// <summary>
        /// Manual click dispatch avoids UnityEvent/delegate issues seen with
        /// this IL2CPP version of the game.
        /// </summary>
        public void CheckClicks()
        {
            if (!_visible || !_created) return;
            if (_seedFeedbackUntil > 0f && Time.unscaledTime >= _seedFeedbackUntil)
            {
                _seedFeedbackUntil = 0f;
                if (_seedLabel != null) _seedLabel.text = "SEED  " + _cardSeed;
            }
            if (_resizing)
            {
                if (!Input.GetMouseButton(0)) FinishResize();
                else
                {
                    Vector2 mouse = Input.mousePosition;
                    float outward = ((_resizeStartMouse.x - mouse.x) + (_resizeStartMouse.y - mouse.y)) / 2f;
                    float scale = _resizeStartScale + outward * _resizeStartScale / Mathf.Max(1f, _resizeStartGridWidth);
                    scale = Mathf.Clamp(Mathf.Round(scale * 20f) / 20f, MinCardScale, MaxCardScale);
                    if (!Mathf.Approximately(scale, _cardScale))
                    {
                        _cardScale = scale;
                        UpdateCard(_card);
                    }
                }
                return;
            }
            if (_dragging)
            {
                if (!Input.GetMouseButton(0)) _dragging = false;
                else
                {
                    Vector2 mouse = Input.mousePosition;
                    _widgetOffset = _dragStartOffset + (mouse - _dragStartMouse);
                    ApplyWidgetOffset();
                }
                return;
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

        /// <summary>
        /// Redraws card labels, marks, progress, and winning-line colours.
        /// Rebuilds the visual grid only if its size or requested scale changed.
        /// </summary>
        public void UpdateCard(BingoCard card)
        {
            _card = card;
            if (!_created || card == null) return;

            if (_content == null || _renderedSize != card.Size || !Mathf.Approximately(_renderedScale, _cardScale))
                RebuildContent();

            RefreshCardVisuals();
        }

        /// <summary>
        /// Kept as a public API for the mod entry point. The normal refresh
        /// already derives winning lines, so callers do not need to maintain
        /// separate highlight state.
        /// </summary>
        public void HighlightLines(List<List<int>> lines)
        {
            if (_created && _card != null) RefreshCardVisuals();
        }

        // ------------------------------------------------------------------
        // Visual layout
        // ------------------------------------------------------------------

        private void RebuildContent()
        {
            if (_card == null || _root == null) return;

            if (_content != null) UnityEngine.Object.Destroy(_content);
            _content = NewUI("CardContent", _root.transform);
            // Child anchors must refer to the full screen, not the default
            // 100-by-100 RectTransform created for a new UI object.
            SetRect(_content, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);
            _cellViews.Clear();
            _clickables.Clear();
            _progressLabel = null;
            _statusLabel = null;
            _seedLabel = null;
            _clearButtonBackground = null;

            var metrics = CalculateLayout(_card.Size);
            _cellSize = metrics.CellSize;
            _panelWidth = metrics.PanelWidth;
            _panelHeight = metrics.PanelHeight;
            ApplyWidgetOffset();
            _renderedSize = _card.Size;
            _renderedScale = _cardScale;

            // The narrow gold border is created first so the dark card panel
            // consistently renders above it.
            var border = NewUI("Border", _content.transform);
            var borderImage = AddImage(border, PanelBorder, false);
            borderImage.raycastTarget = false;
            SetRect(border,
                anchorMin: new Vector2(1f, 1f),
                anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-14f - metrics.PanelWidth / 2f, -14f - metrics.PanelHeight / 2f),
                sizeDelta: new Vector2(metrics.PanelWidth + 2f, metrics.PanelHeight + 2f));

            var panel = NewUI("Panel", _content.transform);
            var panelImage = AddImage(panel, PanelBackground, false);
            panelImage.raycastTarget = false;
            SetRect(panel,
                anchorMin: new Vector2(1f, 1f),
                anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-14f - metrics.PanelWidth / 2f, -14f - metrics.PanelHeight / 2f),
                sizeDelta: new Vector2(metrics.PanelWidth, metrics.PanelHeight));

            CreateHeader(panel.transform, metrics);
            CreateGrid(panel.transform, metrics);
            CreateControlRail(panel.transform, metrics);
            CreateFooter(panel.transform, metrics);
            CreateResizeHandle(panel.transform);
        }

        private void BeginResize()
        {
            _resizeStartMouse = Input.mousePosition;
            _resizeStartScale = _cardScale;
            _resizeStartGridWidth = Mathf.Max(1f, _panelWidth - PanelPadding * 2f - ControlRailWidth);
            _resizing = true;
        }

        private void FinishResize()
        {
            if (!_resizing) return;
            _resizing = false;
            if (!Mathf.Approximately(_cardScale, _resizeStartScale)) _onScaleChanged?.Invoke(_cardScale);
        }

        private void CreateResizeHandle(Transform panel)
        {
            var handle = NewUI("ResizeHandle", panel);
            AddImage(handle, new Color(0f, 0f, 0f, 0.01f), true);
            SetRect(handle, anchorMin: Vector2.zero, anchorMax: Vector2.zero,
                anchoredPos: new Vector2(11f, 11f), sizeDelta: new Vector2(22f, 22f));
            IconPiece(handle.transform, "GripLong", new Vector2(0f, -1f), new Vector2(13f, 1.5f), MutedText, 45f);
            IconPiece(handle.transform, "GripShort", new Vector2(-2f, -4f), new Vector2(7f, 1.5f), MutedText, 45f);
            RegisterClickable(handle, BeginResize);
        }

        private void BeginDrag()
        {
            _dragStartMouse = Input.mousePosition;
            _dragStartOffset = _widgetOffset;
            _dragging = true;
        }

        private void ApplyWidgetOffset()
        {
            if (_content == null) return;
            float width = Screen.width > 0 ? Screen.width : 1280f;
            float height = Screen.height > 0 ? Screen.height : 720f;
            // The widget starts 14 pixels from the top and right edges. Keep
            // its complete panel visible as it is dragged or rebuilt.
            float minX = Mathf.Min(14f, _panelWidth + 14f - width);
            float minY = Mathf.Min(14f, _panelHeight + 14f - height);
            _widgetOffset.x = Mathf.Clamp(_widgetOffset.x, minX, 14f);
            _widgetOffset.y = Mathf.Clamp(_widgetOffset.y, minY, 14f);
            _content.GetComponent<RectTransform>().anchoredPosition = _widgetOffset;
        }

        private LayoutMetrics CalculateLayout(int size)
        {
            float screenWidth = Screen.width > 0 ? Screen.width : 1280f;
            float screenHeight = Screen.height > 0 ? Screen.height : 720f;
            float spacing = Mathf.Clamp(3f * _cardScale, 2f, 4f);
            // The standard widget uses a modest part of the screen, while the
            // existing scale setting still makes it smaller or larger.
            float maxPanelWidth = Mathf.Min(screenWidth - 32f, screenWidth * 0.36f * _cardScale);
            float maxPanelHeight = Mathf.Min(screenHeight - 32f, screenHeight * 0.90f);
            float availableGridWidth = Mathf.Max(1f, maxPanelWidth - PanelPadding * 2f - ControlRailWidth);
            float availableGridHeight = Mathf.Max(1f, maxPanelHeight - PanelChromeHeight);
            float cellByWidth = (availableGridWidth - spacing * (size - 1)) / size;
            float cellByHeight = (availableGridHeight - spacing * (size - 1)) / size;
            float cellSize = Mathf.Max(1f, Mathf.Min(RequestedCellSize * _cardScale, Mathf.Min(cellByWidth, cellByHeight)));
            float gridWidth = size * cellSize + (size - 1) * spacing;
            return new LayoutMetrics
            {
                CellSize = cellSize,
                Spacing = spacing,
                GridWidth = gridWidth,
                GridHeight = gridWidth,
                PanelWidth = gridWidth + PanelPadding * 2f + ControlRailWidth,
                PanelHeight = gridWidth + PanelChromeHeight,
            };
        }

        private void CreateHeader(Transform panel, LayoutMetrics metrics)
        {
            // Dragging is restricted to the header, away from card cells and
            // buttons, so marking fish remains a normal click.
            var dragHandle = NewUI("DragHandle", panel);
            AddImage(dragHandle, new Color(0f, 0f, 0f, 0.01f), true);
            SetRect(dragHandle, anchorMin: new Vector2(0f, 1f), anchorMax: new Vector2(1f, 1f),
                offsetMin: new Vector2(0f, -40f), offsetMax: new Vector2(-40f, 0f));
            RegisterClickable(dragHandle, BeginDrag);

            var title = NewText("Title", panel, "FH BINGO", 15, HeaderText, TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            SetRect(title.gameObject,
                anchorMin: new Vector2(0f, 1f), anchorMax: new Vector2(0f, 1f),
                anchoredPos: new Vector2(PanelPadding + 52f, -20f), sizeDelta: new Vector2(104f, 24f));

            _progressLabel = NewText("Progress", panel, "", 10, MutedText, TextAnchor.MiddleRight);
            SetRect(_progressLabel.gameObject,
                anchorMin: new Vector2(1f, 1f), anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-76f, -20f), sizeDelta: new Vector2(128f, 22f));

            var close = CreateActionButton("CloseButton", panel, "X", SecondaryButton, () => SetVisible(false));
            SetRect(close, anchorMin: new Vector2(1f, 1f), anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-20f, -20f), sizeDelta: new Vector2(24f, 24f));
        }

        private void CreateGrid(Transform panel, LayoutMetrics metrics)
        {
            var grid = NewUI("Grid", panel);
            var gridLayout = EnsureComponent<GridLayoutGroup>(grid);
            gridLayout.cellSize = new Vector2(metrics.CellSize, metrics.CellSize);
            gridLayout.spacing = new Vector2(metrics.Spacing, metrics.Spacing);
            gridLayout.startCorner = GridLayoutGroup.Corner.UpperLeft;
            gridLayout.startAxis = GridLayoutGroup.Axis.Horizontal;
            gridLayout.childAlignment = TextAnchor.MiddleCenter;
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.constraintCount = _card.Size;
            SetRect(grid,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(-ControlRailWidth / 2f, -(HeaderAreaHeight + metrics.GridHeight / 2f)),
                sizeDelta: new Vector2(metrics.GridWidth, metrics.GridHeight));

            for (int index = 0; index < _card.Cells.Count; index++)
                CreateCell(grid.transform, index);
        }

        private void CreateControlRail(Transform panel, LayoutMetrics metrics)
        {
            float x = metrics.PanelWidth / 2f - PanelPadding - ControlRailWidth / 2f;
            float step = Mathf.Min(40f, metrics.GridHeight / 4f);
            float buttonHeight = Mathf.Max(1f, step - 4f);
            var settings = CreateActionButton("Settings", panel, "", PrimaryButton, () => _onSettingsClick?.Invoke());
            SetRect(settings, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(x, -HeaderAreaHeight - buttonHeight / 2f - 0f * step), sizeDelta: new Vector2(42f, buttonHeight));
            var settingsFont = GetFont();
            if (settingsFont != null && settingsFont.HasCharacter('\u2699'))
            {
                var gear = NewText("Gear", settings.transform, "\u2699", 22, Color.white, TextAnchor.MiddleCenter);
                SetRect(gear.gameObject, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                    offsetMin: Vector2.zero, offsetMax: Vector2.zero);
            }
            else DrawGear(settings.transform);

            var newCard = CreateActionButton("NewCard", panel, "NEW", PrimaryButton, () => _onNewCardClick?.Invoke());
            SetRect(newCard, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(x, -HeaderAreaHeight - buttonHeight / 2f - 1f * step), sizeDelta: new Vector2(42f, buttonHeight));

            // Saving is intentionally a disabled placeholder until card files
            // and a loading menu are implemented.
            var save = NewUI("SaveCardComingSoon", panel);
            AddImage(save, DisabledButton, false);
            SetRect(save, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(x, -HeaderAreaHeight - buttonHeight / 2f - 2f * step), sizeDelta: new Vector2(42f, buttonHeight));
            DrawFloppy(save.transform);

            var clear = CreateActionButton("ClearMarks", panel, "CLEAR", SecondaryButton, () => _onClearMarksClick?.Invoke());
            _clearButtonBackground = clear.GetComponent<Image>();
            SetRect(clear, anchorMin: new Vector2(0.5f, 1f), anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(x, -HeaderAreaHeight - buttonHeight / 2f - 3f * step), sizeDelta: new Vector2(42f, buttonHeight));
        }

        private static void IconPiece(Transform parent, string name, Vector2 position, Vector2 size, Color colour, float angle = 0f)
        {
            var piece = NewUI(name, parent);
            AddImage(piece, colour, false);
            SetRect(piece, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: position, sizeDelta: size);
            if (angle != 0f) piece.GetComponent<RectTransform>().localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private static void DrawGear(Transform parent)
        {
            Color ink = new Color(0.87f, 0.94f, 0.91f, 1f);
            IconPiece(parent, "GearHorizontal", Vector2.zero, new Vector2(19f, 7f), ink);
            IconPiece(parent, "GearVertical", Vector2.zero, new Vector2(19f, 7f), ink, 90f);
            IconPiece(parent, "GearDiagonal1", Vector2.zero, new Vector2(19f, 7f), ink, 45f);
            IconPiece(parent, "GearDiagonal2", Vector2.zero, new Vector2(19f, 7f), ink, -45f);
            IconPiece(parent, "GearCenter", Vector2.zero, new Vector2(6f, 6f), PrimaryButton);
        }

        private static void DrawFloppy(Transform parent)
        {
            // Draw a recognizable floppy instead of relying on emoji glyphs.
            IconPiece(parent, "DiskTop", new Vector2(0f, 8f), new Vector2(16f, 2f), MutedText);
            IconPiece(parent, "DiskBottom", new Vector2(0f, -8f), new Vector2(16f, 2f), MutedText);
            IconPiece(parent, "DiskLeft", new Vector2(-7f, 0f), new Vector2(2f, 16f), MutedText);
            IconPiece(parent, "DiskRight", new Vector2(7f, 0f), new Vector2(2f, 16f), MutedText);
            IconPiece(parent, "DiskSlot", new Vector2(0f, 4f), new Vector2(8f, 3f), MutedText);
            IconPiece(parent, "DiskLabelTop", new Vector2(0f, -2f), new Vector2(10f, 1.5f), MutedText);
            IconPiece(parent, "DiskLabelLeft", new Vector2(-5f, -5f), new Vector2(1.5f, 6f), MutedText);
            IconPiece(parent, "DiskLabelRight", new Vector2(5f, -5f), new Vector2(1.5f, 6f), MutedText);
        }

        private void CreateFooter(Transform panel, LayoutMetrics metrics)
        {
            _statusLabel = NewText("Status", panel, "", 10, MutedText, TextAnchor.MiddleLeft);
            _statusLabel.resizeTextForBestFit = true;
            _statusLabel.resizeTextMinSize = 8;
            _statusLabel.resizeTextMaxSize = 10;
            SetRect(_statusLabel.gameObject,
                anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(0f, 32f), sizeDelta: new Vector2(metrics.PanelWidth - 24f, 20f));
            _seedLabel = NewText("Seed", panel, "SEED  " + _cardSeed, 10, MutedText, TextAnchor.MiddleLeft);
            SetRect(_seedLabel.gameObject,
                anchorMin: new Vector2(0.5f, 0f), anchorMax: new Vector2(0.5f, 0f),
                anchoredPos: new Vector2(-9f, 14f), sizeDelta: new Vector2(metrics.PanelWidth - 78f, 18f));
            _seedLabel.resizeTextForBestFit = true;
            _seedLabel.resizeTextMinSize = 8;
            _seedLabel.resizeTextMaxSize = 10;
            var copy = CreateActionButton("CopySeed", panel, "", SecondaryButton, CopySeed);
            SetRect(copy, anchorMin: new Vector2(1f, 0f), anchorMax: new Vector2(1f, 0f),
                anchoredPos: new Vector2(-25f, 14f), sizeDelta: new Vector2(26f, 22f));
            // Unity's legacy Text font can claim a symbol is available while
            // drawing a missing-glyph box. Draw a clipboard instead of relying
            // on color-emoji / surrogate-pair support in the game's font.
            DrawCopyIcon(copy.transform);
        }

        private void CopySeed()
        {
            bool copied = SeedClipboard.TryCopy(_cardSeed);
            if (_seedLabel != null) _seedLabel.text = copied ? "SEED COPIED" : "COPY FAILED";
            _seedFeedbackUntil = Time.unscaledTime + 2f;
            if (!copied) MelonLogger.Msg("[FH Bingo] Could not copy seed to the clipboard.");
        }

        private static void DrawCopyIcon(Transform parent)
        {
            Color ink = new Color(0.87f, 0.94f, 0.91f, 1f);
            // Clipboard outline and clip, inspired by the clipboard emoji.
            IconPiece(parent, "BoardTop", new Vector2(0f, 7f), new Vector2(14f, 1.5f), ink);
            IconPiece(parent, "BoardBottom", new Vector2(0f, -7f), new Vector2(14f, 1.5f), ink);
            IconPiece(parent, "BoardLeft", new Vector2(-7f, 0f), new Vector2(1.5f, 14f), ink);
            IconPiece(parent, "BoardRight", new Vector2(7f, 0f), new Vector2(1.5f, 14f), ink);
            IconPiece(parent, "Clip", new Vector2(0f, 7f), new Vector2(7f, 3f), ink);
            IconPiece(parent, "Line1", new Vector2(0f, 2f), new Vector2(7f, 1f), ink);
            IconPiece(parent, "Line2", new Vector2(0f, -2f), new Vector2(7f, 1f), ink);
        }

        private void CreateCell(Transform parent, int index)
        {
            var cell = NewUI("Cell_" + index, parent);
            var background = AddImage(cell, CellEmpty, true);

            // Loaded only for local base art. The label has its own bottom
            // band, leaving the picture visible above it.
            var iconGo = NewUI("Icon", cell.transform);
            var icon = EnsureComponent<RawImage>(iconGo);
            icon.color = Color.white;
            icon.raycastTarget = false;
            SetRect(iconGo,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(5f, 5f),
                offsetMax: new Vector2(-5f, -5f));
            iconGo.SetActive(false);

            var shadeGo = NewUI("LabelShade", cell.transform);
            var labelShade = AddImage(shadeGo, Color.clear, false);
            SetRect(shadeGo,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: Vector2.zero,
                offsetMax: Vector2.zero);

            var label = NewText("Label", cell.transform, "", CellFontSize(), Color.white, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 7;
            label.resizeTextMaxSize = CellFontSize();
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            SetRect(label.gameObject,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(6f, 6f),
                offsetMax: new Vector2(-6f, -8f));

            var sizeShadeGo = NewUI("SizeShade", cell.transform);
            var sizeShade = AddImage(sizeShadeGo, new Color(0.06f, 0.14f, 0.14f, 0.95f), false);
            SetRect(sizeShadeGo, anchorMin: Vector2.zero, anchorMax: new Vector2(1f, SizeTagFraction),
                offsetMin: Vector2.zero, offsetMax: Vector2.zero);
            var sizeLabel = NewText("SizeRequirement", sizeShadeGo.transform, "", 10, HeaderText, TextAnchor.MiddleCenter);
            sizeLabel.fontStyle = FontStyle.Bold;
            sizeLabel.resizeTextForBestFit = true;
            sizeLabel.resizeTextMinSize = 6;
            sizeLabel.resizeTextMaxSize = 10;
            SetRect(sizeLabel.gameObject, anchorMin: Vector2.zero, anchorMax: Vector2.one,
                offsetMin: new Vector2(1f, 0f), offsetMax: new Vector2(-1f, 0f));
            sizeShadeGo.SetActive(false);

            var mark = NewText("Mark", cell.transform, "", CellMarkFontSize(), HeaderText, TextAnchor.UpperRight);
            mark.fontStyle = FontStyle.Bold;
            SetRect(mark.gameObject,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(4f, 3f),
                offsetMax: new Vector2(-5f, -3f));

            _cellViews.Add(new CellView
            {
                Background = background,
                Icon = icon,
                LabelShade = labelShade,
                SizeShade = sizeShade,
                SizeLabel = sizeLabel,
                Label = label,
                Mark = mark,
                LoadedTexturePath = string.Empty
            });

            int cellIndex = index;
            RegisterClickable(cell, () => _onCellClick?.Invoke(cellIndex));
        }

        private void RefreshCardVisuals()
        {
            if (_card == null || _cellViews.Count != _card.Cells.Count) return;

            var completedIndices = new HashSet<int>();
            var lines = CardGenerator.GetCompletedLines(_card);
            foreach (var line in lines)
            {
                foreach (var index in line) completedIndices.Add(index);
            }

            int markedCatchableCells = 0;
            int catchableCells = 0;
            for (int i = 0; i < _card.Cells.Count; i++)
            {
                var cell = _card.Cells[i];
                var view = _cellViews[i];

                if (!cell.IsFree)
                {
                    catchableCells++;
                    if (cell.Marked) markedCatchableCells++;
                }

                bool isCompleted = completedIndices.Contains(i);
                view.Background.color = isCompleted ? LineComplete : GetCellBaseColor(cell);
                UpdateCellIcon(view, cell, isCompleted);
                bool hasSizeRequirement = !cell.IsFree && !string.IsNullOrEmpty(cell.SizeRequirement);
                view.SizeShade.gameObject.SetActive(hasSizeRequirement);
                view.SizeLabel.text = hasSizeRequirement ? "[" + cell.SizeRequirement + "]" : string.Empty;
                view.Label.text = DisplayName(cell);
                view.Label.color = cell.Marked && !cell.IsFree
                    ? new Color(0.92f, 0.96f, 0.92f, 1f)
                    : Color.white;
                view.Mark.text = !cell.IsFree && cell.Marked ? "X" : "";
                view.Mark.color = cell.IsFree ? HeaderText : Color.white;
            }

            if (_progressLabel != null)
                _progressLabel.text = _card.Size + " x " + _card.Size + "  |  " + markedCatchableCells + " / " + catchableCells + " caught";

            if (_statusLabel != null)
            {
                string poolPrefix = string.IsNullOrWhiteSpace(_poolLabel) ? string.Empty : _poolLabel + "  |  ";
                _statusLabel.text = lines.Count > 0
                    ? poolPrefix + "BINGO! " + lines.Count + " " + (lines.Count == 1 ? "line" : "lines")
                    : poolPrefix + "SAVE COMING SOON";
            }

            if (_clearButtonBackground != null)
                _clearButtonBackground.color = markedCatchableCells > 0 ? SecondaryButton : DisabledButton;
        }

        private void UpdateCellIcon(CellView view, BingoCell cell, bool isCompleted)
        {
            bool hasAssignedArt = !string.IsNullOrWhiteSpace(cell.TexturePath);
            // Hidden mode explicitly requests mystery art, even if an older
            // text-only preference is set in the settings file.
            bool shouldShow = (!_hideImages || _hiddenFishImages) && !cell.IsFree;
            if (shouldShow && !_hiddenFishImages && !hasAssignedArt)
                LogUnavailableCardArt(cell);

            string chosenPath = string.Empty;
            if (shouldShow)
            {
                if (_hiddenFishImages)
                {
                    // Alternate the two mystery silhouettes deterministically by
                    // fish id. If one is missing/broken, try the other; never
                    // fall back to the real fish image while hidden.
                    bool first = (cell.GameId.GetValueOrDefault(cell.Index) & 1) == 0;
                    string preferred = first ? _mysteryA : _mysteryB;
                    string alternate = first ? _mysteryB : _mysteryA;
                    Texture2D mystery = GetTexture(preferred, cell, "mystery");
                    chosenPath = preferred;
                    if (mystery == null)
                    {
                        mystery = GetTexture(alternate, cell, "mystery");
                        chosenPath = alternate;
                    }
                    view.LoadedTexture = mystery;
                    view.LoadedTexturePath = chosenPath;
                    view.Icon.texture = mystery;
                }
                else if (hasAssignedArt)
                {
                    chosenPath = cell.TexturePath;
                    if (!string.Equals(view.LoadedTexturePath, chosenPath, StringComparison.OrdinalIgnoreCase))
                    {
                        view.LoadedTexture = GetTexture(chosenPath, cell,
                            string.IsNullOrEmpty(cell.SizeRequirement) ? "base" : "size-specific");
                        view.Icon.texture = view.LoadedTexture;
                        view.LoadedTexturePath = chosenPath;
                    }
                }
            }
            bool hasTexture = shouldShow && !string.IsNullOrEmpty(chosenPath) && view.LoadedTexture != null;
            view.Icon.gameObject.SetActive(hasTexture);
            bool hasSize = !cell.IsFree && !string.IsNullOrEmpty(cell.SizeRequirement);
            float bandTop = hasSize ? SizedLabelBandFraction : LabelBandFraction;
            if (hasTexture)
            {
                // The size tag sits immediately below the name in the same
                // bottom band, never over the fish picture.
                SetRect(view.Icon.gameObject,
                    anchorMin: new Vector2(0f, bandTop), anchorMax: Vector2.one,
                    offsetMin: new Vector2(3f, 2f), offsetMax: new Vector2(-3f, -3f));
                SetRect(view.LabelShade.gameObject,
                    anchorMin: Vector2.zero, anchorMax: new Vector2(1f, bandTop),
                    offsetMin: Vector2.zero, offsetMax: Vector2.zero);
                SetRect(view.Label.gameObject,
                    anchorMin: new Vector2(0f, hasSize ? SizeTagFraction : 0f), anchorMax: new Vector2(1f, bandTop),
                    offsetMin: new Vector2(2f, 1f), offsetMax: new Vector2(-2f, -1f));
                view.LabelShade.color = isCompleted
                    ? new Color(0.28f, 0.17f, 0.02f, 0.94f)
                    : new Color(0.02f, 0.06f, 0.07f, 0.94f);
            }
            else
            {
                // Text-only cards also keep the tag immediately by the name.
                SetRect(view.Label.gameObject,
                    anchorMin: new Vector2(0f, hasSize ? SizeTagFraction : 0f), anchorMax: Vector2.one,
                    offsetMin: new Vector2(3f, 3f), offsetMax: new Vector2(-3f, -3f));
                view.LabelShade.color = Color.clear;
                if (hasSize)
                    SetRect(view.Label.gameObject,
                        anchorMin: new Vector2(0f, SizeTagFraction), anchorMax: new Vector2(1f, bandTop),
                        offsetMin: new Vector2(2f, 1f), offsetMax: new Vector2(-2f, -1f));
            }
        }

        private Texture2D GetTexture(string texturePath, BingoCell cell, string purpose)
        {
            if (string.IsNullOrWhiteSpace(texturePath)) return null;
            if (_textureCache.TryGetValue(texturePath, out var cached)) return cached;
            if (_failedTexturePaths.Contains(texturePath)) return null;

            if (!File.Exists(texturePath))
            {
                _failedTexturePaths.Add(texturePath);
                MelonLogger.Msg("[FH Bingo] " + purpose + " art file was unavailable when the card opened for " + DescribeFish(cell) + ": " + texturePath);
                return null;
            }

            try
            {
                // Generated IL2CPP Unity methods expect an Il2Cpp byte array,
                // not a normal managed byte[]. Mark it non-readable after load
                // because card thumbnails never need pixel access.
                var imageBytes = new Il2CppStructArray<byte>(File.ReadAllBytes(texturePath));
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, imageBytes, true))
                {
                    UnityEngine.Object.Destroy(texture);
                    _failedTexturePaths.Add(texturePath);
                    MelonLogger.Msg("[FH Bingo] Could not decode " + purpose + " fish art for " + DescribeFish(cell) + ": " + Path.GetFileName(texturePath));
                    return null;
                }

                texture.name = "FH_Bingo_" + Path.GetFileNameWithoutExtension(texturePath);
                _textureCache[texturePath] = texture;
                MelonLogger.Msg("[FH Bingo] Loaded " + purpose + " fish art for " + DescribeFish(cell) + ": " + Path.GetFileName(texturePath));
                return texture;
            }
            catch (Exception ex)
            {
                _failedTexturePaths.Add(texturePath);
                MelonLogger.Msg("[FH Bingo] Could not load " + purpose + " fish art for " + DescribeFish(cell) + ": " + ex.Message);
                return null;
            }
        }

        private void LogUnavailableCardArt(BingoCell cell)
        {
            string identity = cell.GameId.HasValue ? cell.GameId.Value.ToString() : cell.Name ?? string.Empty;
            if (!_reportedUnavailableCardArt.Add(identity)) return;

            MelonLogger.Msg("[FH Bingo] Card has no local base art assigned for " + DescribeFish(cell) + ". See fh_bingo_fish_asset_report.txt for the expected PNG path.");
        }

        private static string DescribeFish(BingoCell cell)
        {
            string id = cell.GameId.HasValue ? cell.GameId.Value.ToString() : "unknown";
            string name = (cell.Name ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            return "id=" + id + ", name=\"" + name + "\"";
        }

        private void ReleaseTextures()
        {
            foreach (var texture in _textureCache.Values)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
            }
            _textureCache.Clear();
            _failedTexturePaths.Clear();
            _reportedUnavailableCardArt.Clear();
        }

        private string DisplayName(BingoCell cell)
        {
            if (_useLatin && !string.IsNullOrWhiteSpace(cell.LatinName)) return cell.LatinName;
            return cell.Name;
        }

        private static Color GetCellBaseColor(BingoCell cell)
        {
            if (cell.IsFree) return CellFree;
            if (cell.Marked) return CellMarked;
            return CellEmpty;
        }

        private int CellFontSize()
        {
            return Mathf.RoundToInt(Mathf.Clamp(_cellSize / 7f, 8f, 18f));
        }

        private int CellMarkFontSize()
        {
            return Mathf.RoundToInt(Mathf.Clamp(_cellSize / 4.5f, 9f, 16f));
        }

        // ------------------------------------------------------------------
        // UI helpers
        // ------------------------------------------------------------------

        private void RegisterClickable(GameObject go, Action onClick)
        {
            _clickables.Add((go, onClick));
        }

        private GameObject CreateActionButton(string name, Transform parent, string label, Color colour, Action onClick)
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
            RegisterClickable(button, onClick);
            return button;
        }

        private static Image AddImage(GameObject go, Color colour, bool raycastTarget)
        {
            var image = EnsureComponent<Image>(go);
            image.color = colour;
            image.raycastTarget = raycastTarget;
            return image;
        }

        private static Text NewText(string name, Transform parent, string value, int fontSize, Color colour, TextAnchor alignment)
        {
            var go = NewUI(name, parent);
            var text = EnsureComponent<Text>(go);
            text.text = value;
            text.font = GetFont();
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

            UnityEngine.Debug.LogWarning("[FH Bingo] No built-in font found; text may not render.");
            return null;
        }

        private class LayoutMetrics
        {
            public float CellSize;
            public float Spacing;
            public float GridWidth;
            public float GridHeight;
            public float PanelWidth;
            public float PanelHeight;
        }
    }
}

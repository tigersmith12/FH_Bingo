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
        private const float RequestedCellSize = 100f;
        private const float PanelPadding = 24f;
        private const float HeaderAreaHeight = 96f;
        private const float ActionRowHeight = 36f;
        private const float FooterHeight = 18f;
        private const float PanelChromeHeight = 190f;

        private GameObject _root;
        private GameObject _content;
        private Canvas _canvas;
        private bool _visible;
        private bool _created;

        private BingoCard _card;
        private Action<int> _onCellClick;
        private Action _onClearMarksClick;
        private Action _onSettingsClick;

        // Appearance settings. Localized names and local game thumbnails are
        // optional per-cell data, so these controls still work when a game
        // installation has a missing or incomplete asset.
        private bool _useLatin;
        private bool _hideImages;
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
        private Image _clearButtonBackground;

        private static readonly Color PanelBackground = new Color(0.055f, 0.075f, 0.10f, 0.98f);
        private static readonly Color PanelBorder = new Color(0.86f, 0.69f, 0.20f, 1f);
        private static readonly Color HeaderText = new Color(1f, 0.88f, 0.52f, 1f);
        private static readonly Color MutedText = new Color(0.66f, 0.73f, 0.80f, 1f);
        private static readonly Color CellEmpty = new Color(0.12f, 0.16f, 0.21f, 1f);
        private static readonly Color CellFree = new Color(0.13f, 0.36f, 0.65f, 1f);
        private static readonly Color CellMarked = new Color(0.12f, 0.52f, 0.28f, 1f);
        private static readonly Color LineComplete = new Color(0.82f, 0.59f, 0.10f, 1f);
        private static readonly Color PrimaryButton = new Color(0.16f, 0.43f, 0.75f, 1f);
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

        public void SetSettingsClickHandler(Action onSettingsClick) => _onSettingsClick = onSettingsClick;

        /// <summary>
        /// Applies appearance settings. A scale change rebuilds only the visual
        /// layout; it does not replace the card or erase marked squares.
        /// </summary>
        public void SetSettings(bool useLatin, bool hideImages, float cardScale)
        {
            _useLatin = useLatin;
            _hideImages = hideImages;
            _cardScale = Mathf.Clamp(cardScale, 0.75f, 1.25f);
            if (_created && _card != null) UpdateCard(_card);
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

        public void ToggleVisible()
        {
            SetVisible(!_visible);
        }

        public void SetVisible(bool visible)
        {
            if (visible) EnsureCreated();
            if (_visible == visible) return;

            _visible = visible;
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
            if (!_visible || !_created || !Input.GetMouseButtonDown(0)) return;
            if (EventSystem.current == null) return;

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
            _cellViews.Clear();
            _clickables.Clear();
            _progressLabel = null;
            _statusLabel = null;
            _clearButtonBackground = null;

            var metrics = CalculateLayout(_card.Size);
            _cellSize = metrics.CellSize;
            _renderedSize = _card.Size;
            _renderedScale = _cardScale;

            // The narrow gold border is created first so the dark card panel
            // consistently renders above it.
            var border = NewUI("Border", _content.transform);
            var borderImage = AddImage(border, PanelBorder, false);
            borderImage.raycastTarget = false;
            SetRect(border,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(metrics.PanelWidth + 6f, metrics.PanelHeight + 6f));

            var panel = NewUI("Panel", _content.transform);
            var panelImage = AddImage(panel, PanelBackground, false);
            panelImage.raycastTarget = false;
            SetRect(panel,
                anchorMin: new Vector2(0.5f, 0.5f),
                anchorMax: new Vector2(0.5f, 0.5f),
                anchoredPos: Vector2.zero,
                sizeDelta: new Vector2(metrics.PanelWidth, metrics.PanelHeight));

            CreateHeader(panel.transform, metrics);
            CreateColumnHeaders(panel.transform, metrics);
            CreateGrid(panel.transform, metrics);
            CreateActionRow(panel.transform, metrics);
            CreateFooter(panel.transform, metrics);
        }

        private LayoutMetrics CalculateLayout(int size)
        {
            // Respect the requested setting, but never let a large card run off
            // a normal game resolution. The card remains legible at 7x7.
            float screenWidth = Screen.width > 0 ? Screen.width : 1280f;
            float screenHeight = Screen.height > 0 ? Screen.height : 720f;
            float spacing = Mathf.Clamp(4f * _cardScale, 3f, 6f);
            float requestedCell = RequestedCellSize * _cardScale;
            float availableGridWidth = Mathf.Max(180f, screenWidth - 96f);
            float availableGridHeight = Mathf.Max(180f, screenHeight - 220f);
            float cellByWidth = (availableGridWidth - spacing * (size - 1)) / size;
            float cellByHeight = (availableGridHeight - spacing * (size - 1)) / size;
            float cellSize = Mathf.Min(requestedCell, Mathf.Min(cellByWidth, cellByHeight));
            cellSize = Mathf.Max(40f, cellSize);

            float gridWidth = size * cellSize + (size - 1) * spacing;
            float gridHeight = gridWidth;
            return new LayoutMetrics
            {
                CellSize = cellSize,
                Spacing = spacing,
                GridWidth = gridWidth,
                GridHeight = gridHeight,
                PanelWidth = gridWidth + PanelPadding * 2f,
                PanelHeight = gridHeight + PanelChromeHeight,
            };
        }

        private void CreateHeader(Transform panel, LayoutMetrics metrics)
        {
            var title = NewText("Title", panel, "FH BINGO", 22, HeaderText, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            SetRect(title.gameObject,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -26f),
                sizeDelta: new Vector2(metrics.PanelWidth - 120f, 28f));

            _progressLabel = NewText("Progress", panel, "", 13, MutedText, TextAnchor.MiddleCenter);
            SetRect(_progressLabel.gameObject,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -52f),
                sizeDelta: new Vector2(metrics.PanelWidth - 120f, 20f));

            var closeButton = CreateActionButton("CloseButton", panel, "F1 / X", SecondaryButton, () => SetVisible(false));
            SetRect(closeButton,
                anchorMin: new Vector2(1f, 1f),
                anchorMax: new Vector2(1f, 1f),
                anchoredPos: new Vector2(-16f, -18f),
                sizeDelta: new Vector2(64f, 26f));
        }

        private void CreateColumnHeaders(Transform panel, LayoutMetrics metrics)
        {
            var headerRow = NewUI("ColumnHeaders", panel);
            var layout = EnsureComponent<HorizontalLayoutGroup>(headerRow);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.spacing = metrics.Spacing;
            SetRect(headerRow,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -78f),
                sizeDelta: new Vector2(metrics.GridWidth, 20f));

            for (int column = 0; column < _card.Size; column++)
            {
                var header = NewText("Column_" + column, headerRow.transform, HeaderLabel(column, _card.Size), 15, HeaderText, TextAnchor.MiddleCenter);
                header.fontStyle = FontStyle.Bold;
                var element = EnsureComponent<LayoutElement>(header.gameObject);
                element.preferredWidth = metrics.CellSize;
            }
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
                anchoredPos: new Vector2(0f, -(HeaderAreaHeight + metrics.GridHeight / 2f)),
                sizeDelta: new Vector2(metrics.GridWidth, metrics.GridHeight));

            for (int index = 0; index < _card.Cells.Count; index++)
                CreateCell(grid.transform, index);
        }

        private void CreateActionRow(Transform panel, LayoutMetrics metrics)
        {
            var row = NewUI("ActionRow", panel);
            var layout = EnsureComponent<HorizontalLayoutGroup>(row);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            layout.spacing = 8f;
            SetRect(row,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -(HeaderAreaHeight + metrics.GridHeight + 14f + ActionRowHeight / 2f)),
                sizeDelta: new Vector2(metrics.GridWidth, ActionRowHeight));

            var clearButton = CreateActionButton("ClearMarks", row.transform, "CLEAR MARKS", SecondaryButton, () => _onClearMarksClick?.Invoke());
            _clearButtonBackground = clearButton.GetComponent<Image>();
            EnsureComponent<LayoutElement>(clearButton).flexibleWidth = 1f;

            var settingsButton = CreateActionButton("Settings", row.transform, "SETTINGS", PrimaryButton, () => _onSettingsClick?.Invoke());
            EnsureComponent<LayoutElement>(settingsButton).flexibleWidth = 1f;
        }

        private void CreateFooter(Transform panel, LayoutMetrics metrics)
        {
            _statusLabel = NewText("Status", panel, "", 11, MutedText, TextAnchor.MiddleCenter);
            _statusLabel.resizeTextForBestFit = true;
            _statusLabel.resizeTextMinSize = 8;
            _statusLabel.resizeTextMaxSize = 11;
            SetRect(_statusLabel.gameObject,
                anchorMin: new Vector2(0.5f, 1f),
                anchorMax: new Vector2(0.5f, 1f),
                anchoredPos: new Vector2(0f, -(HeaderAreaHeight + metrics.GridHeight + 14f + ActionRowHeight + 10f + FooterHeight / 2f)),
                sizeDelta: new Vector2(metrics.GridWidth, FooterHeight));
        }

        private void CreateCell(Transform parent, int index)
        {
            var cell = NewUI("Cell_" + index, parent);
            var background = AddImage(cell, CellEmpty, true);

            // The image is loaded only when the cell has a matching local PNG.
            // It lives behind a light shade so the fish name stays readable.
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
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = CellFontSize();
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            SetRect(label.gameObject,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                offsetMin: new Vector2(6f, 6f),
                offsetMax: new Vector2(-6f, -8f));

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
                view.Label.text = DisplayName(cell);
                view.Label.color = cell.Marked && !cell.IsFree
                    ? new Color(0.92f, 0.96f, 0.92f, 1f)
                    : Color.white;
                view.Mark.text = cell.IsFree ? "FREE" : cell.Marked ? "X" : "";
                view.Mark.color = cell.IsFree ? HeaderText : Color.white;
            }

            if (_progressLabel != null)
                _progressLabel.text = _card.Size + " x " + _card.Size + "  |  " + markedCatchableCells + " / " + catchableCells + " caught";

            if (_statusLabel != null)
            {
                string poolPrefix = string.IsNullOrWhiteSpace(_poolLabel) ? string.Empty : _poolLabel + "  |  ";
                _statusLabel.text = lines.Count > 0
                    ? poolPrefix + "BINGO! " + lines.Count + " completed " + (lines.Count == 1 ? "line" : "lines")
                    : poolPrefix + "Click a fish after you catch it. F1 closes the card.";
            }

            if (_clearButtonBackground != null)
                _clearButtonBackground.color = markedCatchableCells > 0 ? SecondaryButton : DisabledButton;
        }

        private void UpdateCellIcon(CellView view, BingoCell cell, bool isCompleted)
        {
            bool hasAssignedBaseArt = !string.IsNullOrWhiteSpace(cell.TexturePath);
            bool shouldShow = !_hideImages && !cell.IsFree && hasAssignedBaseArt;

            if (!_hideImages && !cell.IsFree && !hasAssignedBaseArt)
                LogUnavailableCardArt(cell);

            if (shouldShow && !string.Equals(view.LoadedTexturePath, cell.TexturePath, StringComparison.OrdinalIgnoreCase))
            {
                // RawImage exposes a generic Texture wrapper on readback under
                // IL2CPP. Keep our original Texture2D reference instead of
                // casting that wrapper again on later card refreshes.
                view.LoadedTexture = GetTexture(cell);
                view.Icon.texture = view.LoadedTexture;
                view.LoadedTexturePath = cell.TexturePath;
            }

            bool hasTexture = shouldShow && view.LoadedTexture != null;
            view.Icon.gameObject.SetActive(hasTexture);
            view.LabelShade.color = hasTexture
                ? (isCompleted ? new Color(0.45f, 0.27f, 0.02f, 0.62f) : new Color(0.01f, 0.02f, 0.03f, 0.44f))
                : Color.clear;
        }

        private Texture2D GetTexture(BingoCell cell)
        {
            string texturePath = cell.TexturePath;
            if (string.IsNullOrWhiteSpace(texturePath)) return null;
            if (_textureCache.TryGetValue(texturePath, out var cached)) return cached;
            if (_failedTexturePaths.Contains(texturePath)) return null;

            if (!File.Exists(texturePath))
            {
                _failedTexturePaths.Add(texturePath);
                MelonLogger.Msg("[FH Bingo] Base art file was unavailable when the card opened for " + DescribeFish(cell) + ": " + texturePath);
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
                    MelonLogger.Msg("[FH Bingo] Could not decode base fish art for " + DescribeFish(cell) + ": " + Path.GetFileName(texturePath));
                    return null;
                }

                texture.name = "FH_Bingo_" + Path.GetFileNameWithoutExtension(texturePath);
                _textureCache[texturePath] = texture;
                MelonLogger.Msg("[FH Bingo] Loaded base fish art for " + DescribeFish(cell) + ": " + Path.GetFileName(texturePath));
                return texture;
            }
            catch (Exception ex)
            {
                _failedTexturePaths.Add(texturePath);
                MelonLogger.Msg("[FH Bingo] Could not load base fish art for " + DescribeFish(cell) + ": " + ex.Message);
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
            return Mathf.RoundToInt(Mathf.Clamp(_cellSize / 7f, 10f, 16f));
        }

        private int CellMarkFontSize()
        {
            return Mathf.RoundToInt(Mathf.Clamp(_cellSize / 4.5f, 12f, 22f));
        }

        private static string HeaderLabel(int column, int size)
        {
            if (size == 5)
            {
                var bingo = new[] { "B", "I", "N", "G", "O" };
                return bingo[column];
            }
            return (column + 1).ToString();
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

using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_BingoMod;

/// <summary>
/// Unity Canvas overlay that renders the bingo card in-game.
/// Classic bingo card with B-I-N-G-O headers, fish names/pictures,
/// FREE center cell, and cell click marking.
/// </summary>
public class BingoUI
{
    private const int CellSize = 130;
    private const int HeaderHeight = 40;
    private const int Pad = 20;

    private GameObject _root;
    private Canvas _canvas;
    private GridLayoutGroup _grid;
    private bool _visible = false;

    private BingoCard _card = new() { Size = 5, Scope = CardScope.Global, Seed = 0, Cells = new() };
    private Dictionary<int, string> _fishNames = new();
    private Dictionary<int, string> _fishLatin = new();
    private Dictionary<int, string> _mapNames = new();
    private Dictionary<int, Sprite> _fishSprites = new();
    private bool _useLatin = false;
    private bool _hideImages = false;

    // Callback invoked when a cell is clicked — BingoMod wires this to toggle the cell mark.
    private Action<int> _onCellClick = null;

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

    // Currently completed bingo lines
    private HashSet<int> _completedLines = new();

    public BingoUI()
    {
        _root = new GameObject("FH_Bingo_Overlay");
        _root.AddComponent(Il2CppType.Of<RectTransform>());
        UnityEngine.Object.DontDestroyOnLoad(_root);
        CreateRoot();
    }

    /// <summary>Set the callback invoked when a cell is clicked.</summary>
    public void SetCellClickHandler(Action<int> onCellClick)
    {
        _onCellClick = onCellClick;
    }

    /// <summary>Set catalog data dictionaries.</summary>
    public void SetCatalogData(Dictionary<int, string> fishNames,
        Dictionary<int, string> fishLatin,
        Dictionary<int, string> mapNames)
    {
        _fishNames = fishNames;
        _fishLatin = fishLatin;
        _mapNames = mapNames;
    }

    /// <summary>Set whether to show Latin names instead of common names.</summary>
    public void SetUseLatin(bool useLatin)
    {
        _useLatin = useLatin;
        RefreshCellText();
    }

    /// <summary>Set whether to hide cell images (show text only).</summary>
    public void SetHideImages(bool hideImages)
    {
        _hideImages = hideImages;
        RefreshCellImages();
    }

    /// <summary>Set fish sprite lookup for cell pictures.</summary>
    public void SetFishSprites(Dictionary<int, Sprite> sprites)
    {
        _fishSprites = sprites;
        RefreshCellImages();
    }

    /// <summary>Set completed line indices for win highlighting.</summary>
    public void SetCompletedLines(HashSet<int> completedLines)
    {
        _completedLines = completedLines;
        RefreshCellHighlights();
    }

    public void ToggleVisible() => SetVisible(!_visible);

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_root != null) _root.SetActive(visible);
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
            var go = result.gameObject;
            while (go != null)
            {
                foreach (var pair in _clickables.ToList())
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

    public void RegisterClickable(GameObject go, Action onClick)
    {
        _clickables.Add((go, onClick));
    }

    public void SetCard(BingoCard card,
        Dictionary<int, string> fishNames,
        Dictionary<int, string> fishLatin,
        Dictionary<int, string> mapNames)
    {
        _card = card;
        _fishNames = fishNames;
        _fishLatin = fishLatin;
        _mapNames = mapNames;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_root != null)
        {
            int childCount = _root.transform.childCount;
            for (int i = childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_root.transform.GetChild(i).gameObject);
            }
        }
        _canvas = null;
        _grid = null;
        _clickables.Clear();
        _completedLines.Clear();
        CreateRoot();
        RenderCard();
    }

    private void CreateRoot()
    {
        _canvas = _root.GetComponent<Canvas>();
        if (_canvas == null) _canvas = _root.AddComponent<Canvas>();
        if (_canvas == null) throw new System.NullReferenceException("Canvas component is null");
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;

        var scaler = _root.AddComponent(Il2CppType.Of<CanvasScaler>()) as CanvasScaler;
        if (scaler == null) throw new System.NullReferenceException("CanvasScaler component is null");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var raycaster = _root.AddComponent(Il2CppType.Of<GraphicRaycaster>()) as GraphicRaycaster;
        if (raycaster == null) throw new System.NullReferenceException("GraphicRaycaster component is null");

        // Main panel — centered card with headers
        var panel = NewUI("CardPanel", _root.transform);
        var panelImg = panel.AddComponent(Il2CppType.Of<Image>()) as Image;
        if (panelImg == null) throw new System.NullReferenceException("Panel Image component is null");
        panelImg.color = new Color(0.08f, 0.10f, 0.13f, 0.98f);
        SetRect(panel, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero,
            sizeDelta: new Vector2(520 + Pad * 2, 520 + Pad * 2 + HeaderHeight + 60));

        var layout = NewUI("Layout", panel.transform);
        var vl = layout.AddComponent(Il2CppType.Of<VerticalLayoutGroup>()) as VerticalLayoutGroup;
        if (vl == null) throw new System.NullReferenceException("VerticalLayoutGroup component is null");
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(Pad, Pad, Pad, Pad);
        vl.spacing = 12;
        SetRect(layout, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // B-I-N-G-O header row
        var headerRow = NewUI("HeaderRow", layout.transform);
        var hrLayout = headerRow.AddComponent(Il2CppType.Of<HorizontalLayoutGroup>()) as HorizontalLayoutGroup;
        if (hrLayout == null) throw new System.NullReferenceException("HorizontalLayoutGroup component is null");
        hrLayout.childAlignment = TextAnchor.MiddleCenter;
        hrLayout.childForceExpandWidth = true;
        hrLayout.childForceExpandHeight = false;
        hrLayout.spacing = 4;
        SetRect(headerRow, sizeDelta: new Vector2(_card.Size * CellSize + (_card.Size - 1) * 4, HeaderHeight));

        var bingoLetters = new[] { "B", "I", "N", "G", "O" };
        for (int col = 0; col < _card.Size; col++)
        {
            var letter = col < bingoLetters.Length ? bingoLetters[col] : (col + 1).ToString();
            var letterGo = NewUI("Header_" + letter, headerRow.transform);
            var letterTxt = letterGo.AddComponent(Il2CppType.Of<Text>()) as Text;
            if (letterTxt == null) throw new System.NullReferenceException("Header Text component is null");
            letterTxt.text = letter;
            letterTxt.font = GetFont();
            letterTxt.fontSize = 20;
            letterTxt.alignment = TextAnchor.MiddleCenter;
            letterTxt.color = new Color(0.9f, 0.9f, 0.9f);
            SetRect(letterGo, sizeDelta: new Vector2(CellSize, HeaderHeight));
        }

        // Grid
        var gridGo = NewUI("Grid", layout.transform);
        _grid = gridGo.AddComponent(Il2CppType.Of<GridLayoutGroup>()) as GridLayoutGroup;
        if (_grid == null) throw new System.NullReferenceException("GridLayoutGroup component is null");
        _grid.cellSize = new Vector2(CellSize, CellSize);
        _grid.spacing = new Vector2(4, 4);
        _grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        _grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        _grid.childAlignment = TextAnchor.MiddleCenter;
        _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        _grid.constraintCount = _card.Size;
        SetRect(gridGo, sizeDelta: new Vector2(
            _card.Size * CellSize + (_card.Size - 1) * 4,
            _card.Size * CellSize + (_card.Size - 1) * 4));
    }

    private void RenderCard()
    {
        if (_grid == null) return;

        var font = GetFont();

        // Clear existing cells
        int gridChildCount = _grid.transform.childCount;
        for (int i = gridChildCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.Destroy(_grid.transform.GetChild(i).gameObject);
        }

        foreach (var cell in _card.Cells.OrderBy(c => c.Index))
        {
            var cellGo = NewUI("Cell_" + cell.Index, _grid.transform);

            var img = cellGo.AddComponent(Il2CppType.Of<Image>()) as Image;
            if (img == null) throw new System.NullReferenceException("Cell Image component is null");
            img.color = cell.IsFree ? new Color(0.2f, 0.45f, 0.8f, 1f)
                : cell.Marked ? new Color(0.14f, 0.53f, 0.21f, 1f)
                : new Color(0.10f, 0.13f, 0.16f, 1f);

            SetRect(cellGo, sizeDelta: new Vector2(CellSize - 8, CellSize - 8));

            // Image (fish picture) — hidden if _hideImages
            if (!_hideImages && _fishSprites.TryGetValue(cell.SpeciesId, out var sprite))
            {
                var imgGo = NewUI("Image", cellGo.transform);
                var imgComp = imgGo.AddComponent(Il2CppType.Of<Image>()) as Image;
                if (imgComp == null) throw new System.NullReferenceException("Cell Image component is null");
                imgComp.sprite = sprite;
                imgComp.preserveAspect = true;
                imgComp.color = cell.Marked ? new Color(0.7f, 0.7f, 0.7f, 1f) : Color.white;
                SetRect(imgGo, anchorMin: new Vector2(0.25f, 0.25f), anchorMax: new Vector2(0.75f, 0.75f));
            }

            // Label
            var labelGo = NewUI("Label", cellGo.transform);
            var labelTxt = labelGo.AddComponent(Il2CppType.Of<Text>()) as Text;
            if (labelTxt == null) throw new System.NullReferenceException("Cell Label Text component is null");
            labelTxt.text = CellLabel(cell);
            labelTxt.font = font;
            labelTxt.fontSize = 11;
            labelTxt.alignment = TextAnchor.MiddleCenter;
            labelTxt.color = Color.white;
            labelTxt.resizeTextForBestFit = true;
            labelTxt.resizeTextMinSize = 8;
            labelTxt.resizeTextMaxSize = 14;
            SetRect(labelGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            // Mark indicator (✓) — top-right corner
            if (cell.Marked && !cell.IsFree)
            {
                var markGo = NewUI("Mark", cellGo.transform);
                var markTxt = markGo.AddComponent(Il2CppType.Of<Text>()) as Text;
                if (markTxt == null) throw new System.NullReferenceException("Cell Mark Text component is null");
                markTxt.text = "✓";
                markTxt.font = font;
                markTxt.fontSize = 20;
                markTxt.alignment = TextAnchor.MiddleRight;
                markTxt.color = Color.yellow;
                SetRect(markGo, anchorMin: new Vector2(0.0f, 0.0f), anchorMax: new Vector2(0.5f, 0.5f),
                    offsetMin: new Vector2(4, 4), offsetMax: new Vector2(-4, -4));
            }

            // Win line highlight — blue border
            if (_completedLines.Contains(cell.Index))
            {
                var highlightGo = NewUI("Highlight", cellGo.transform);
                var hlImg = highlightGo.AddComponent(Il2CppType.Of<Image>()) as Image;
                if (hlImg == null) throw new System.NullReferenceException("Highlight Image component is null");
                hlImg.color = new Color(1f, 0.8f, 0f, 0.3f);
                SetRect(highlightGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);
                highlightGo.transform.SetAsFirstSibling();
            }

            // Click to toggle — register cell GameObject for click detection via EventSystem raycast
            var idx = cell.Index;
            RegisterClickable(cellGo, () => _onCellClick?.Invoke(idx));
        }
    }

    private string CellLabel(BingoCell cell)
    {
        if (cell.IsFree) return "FREE";

        var sid = cell.SpeciesId;
        string name;

        if (_useLatin)
        {
            if (_fishLatin.TryGetValue(sid, out var latinName))
                name = latinName;
            else if (_fishNames.TryGetValue(sid, out var commonName))
                name = commonName;
            else
                name = "#" + sid;
        }
        else
        {
            if (_fishNames.TryGetValue(sid, out var commonName))
                name = commonName;
            else if (_fishLatin.TryGetValue(sid, out var latinName))
                name = latinName;
            else
                name = "#" + sid;
        }

        if (cell.SizeVariant != -1 && !_hideImages)
        {
            var sizeLabel = cell.SizeVariant switch
            {
                0 => "Tiny",
                1 => "Small",
                2 => "Medium",
                3 => "Large",
                4 => "Trophy",
                _ => ""
            };
            if (!string.IsNullOrEmpty(sizeLabel))
                name += " (" + sizeLabel + ")";
        }

        return name;
    }

    private void RefreshCellText()
    {
        // Re-render to update Latin/common names
        if (_card.Cells != null)
            RenderCard();
    }

    private void RefreshCellImages()
    {
        if (_card.Cells != null)
            RenderCard();
    }

    private void RefreshCellHighlights()
    {
        // Re-render to update win line highlights
        if (_card.Cells != null)
            RenderCard();
    }

    private Font GetFont()
    {
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
}

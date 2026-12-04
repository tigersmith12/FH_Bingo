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
/// Toggle with the configured key (default F1).
/// </summary>
public class BingoUI
{
    private const int CellSize = 140;
    private const int Pad = 24;

    private GameObject _root;
    private Canvas _canvas;
    private GridLayoutGroup _grid;
    private bool _visible = false;

    private BingoCard _card = new() { Size = 5, Scope = CardScope.Global, Seed = 0, Cells = new() };
    private Dictionary<int, string> _fishNames = new();
    private Dictionary<int, string> _fishLatin = new();
    private Dictionary<int, string> _mapNames = new();

    // Callback invoked when a cell is clicked — BingoMod wires this to toggle the cell mark.
    private Action<int> _onCellClick = null;

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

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
            // Walk up the hierarchy — RaycastResult may hit a child (e.g. Text inside a cell),
            // not the parent GameObject we registered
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

    private void Rebuild()
    {
        if (_root != null)
        {
            // Iterate by index to avoid IL2CPP enumerator cast issues with Transform
            int childCount = _root.transform.childCount;
            for (int i = childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_root.transform.GetChild(i).gameObject);
            }
        }
        _canvas = null;
        _grid = null;
        _clickables.Clear();
        CreateRoot();
        RenderCard();
    }

    private void CreateRoot()
    {
        // Canvas — use GetComponent first (AddComponent<T> returns null in IL2CPP
        // when component already exists on the GameObject, e.g. from Rebuild())
        _canvas = _root.GetComponent<Canvas>();
        if (_canvas == null)
            _canvas = _root.AddComponent<Canvas>();
        if (_canvas == null) throw new System.NullReferenceException("Canvas component is null");
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;

        // CanvasScaler
        var scaler = _root.GetComponent<CanvasScaler>();
        if (scaler == null)
            scaler = _root.AddComponent<CanvasScaler>();
        if (scaler == null)
            scaler = _root.AddComponent(Il2CppType.Of<CanvasScaler>()) as CanvasScaler;
        if (scaler == null) throw new System.NullReferenceException("CanvasScaler component is null");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var raycaster = _root.GetComponent<GraphicRaycaster>();
        if (raycaster == null)
            raycaster = _root.AddComponent<GraphicRaycaster>();
        if (raycaster == null) throw new System.NullReferenceException("GraphicRaycaster component is null");

        // Panel
        var panel = NewUI("CardPanel", _root.transform);
        var panelImg = panel.GetComponent<Image>();
        if (panelImg == null)
            panelImg = panel.AddComponent<Image>();
        if (panelImg == null) throw new System.NullReferenceException("Panel Image component is null");
        panelImg.color = new Color(0.05f, 0.07f, 0.09f, 0.95f);
        SetRect(panel, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);

        // Layout
        var layout = NewUI("CardLayout", panel.transform);
        var vl = layout.GetComponent<VerticalLayoutGroup>();
        if (vl == null)
            vl = layout.AddComponent<VerticalLayoutGroup>();
        if (vl == null) throw new System.NullReferenceException("VerticalLayoutGroup component is null");
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = true;   // let grid fill panel width
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(Pad, Pad, Pad, Pad);
        vl.spacing = 16;
        SetRect(layout, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f), anchoredPos: Vector2.zero);

        // Title
        var titleGo = NewUI("Title", layout.transform);
        var titleTxt = titleGo.AddComponent<Text>();
        if (titleTxt == null) throw new System.NullReferenceException("Title Text component is null");
        titleTxt.text = "FH_Bingo — " + _card.Size + "×" + _card.Size + " · Seed " + _card.Seed;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) throw new System.NullReferenceException("Builtin font LegacyRuntime.ttf is null");
        titleTxt.font = font;
        titleTxt.fontSize = 24;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        SetRect(titleGo, sizeDelta: new Vector2(400, 40));

        // Scope label
        var scopeGo = NewUI("Scope", layout.transform);
        var scopeTxt = scopeGo.AddComponent<Text>();
        if (scopeTxt == null) throw new System.NullReferenceException("Scope Text component is null");
        scopeTxt.text = ScopeLabel(_card.Scope);
        scopeTxt.font = font;
        scopeTxt.fontSize = 16;
        scopeTxt.alignment = TextAnchor.MiddleCenter;
        scopeTxt.color = new Color(0.7f, 0.75f, 0.8f);
        SetRect(scopeGo, sizeDelta: new Vector2(400, 24));

        // Grid — explicit column constraint so it lays out as a proper grid
        var gridGo = NewUI("Grid", layout.transform);
        _grid = gridGo.AddComponent<GridLayoutGroup>();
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

        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Clear existing cells — iterate by index to avoid IL2CPP enumerator cast issues
        int gridChildCount = _grid.transform.childCount;
        for (int i = gridChildCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.Destroy(_grid.transform.GetChild(i).gameObject);
        }

        foreach (var cell in _card.Cells.OrderBy(c => c.Index))
        {
            var cellGo = NewUI("Cell_" + cell.Index, _grid.transform);

            var img = cellGo.AddComponent<Image>();
            if (img == null) throw new System.NullReferenceException("Cell Image component is null");
            img.color = cell.IsFree ? new Color(0.12f, 0.43f, 0.92f, 1f)
                : cell.Marked ? new Color(0.14f, 0.53f, 0.21f, 1f)
                : new Color(0.08f, 0.11f, 0.13f, 1f);

            SetRect(cellGo, sizeDelta: new Vector2(CellSize - 8, CellSize - 8));

            // Label
            var labelGo = NewUI("Label", cellGo.transform);
            var labelTxt = labelGo.AddComponent<Text>();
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

            // Mark indicator (✓)
            if (cell.Marked && !cell.IsFree)
            {
                var markGo = NewUI("Mark", cellGo.transform);
                var markTxt = markGo.AddComponent<Text>();
                if (markTxt == null) throw new System.NullReferenceException("Cell Mark Text component is null");
                markTxt.text = "✓";
                markTxt.font = font;
                markTxt.fontSize = 24;
                markTxt.alignment = TextAnchor.MiddleRight;
                markTxt.color = Color.white;
                SetRect(markGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: new Vector2(-4, 0), offsetMax: Vector2.zero);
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
        var name = _fishNames.TryGetValue(sid, out var n)
            ? n : _fishLatin.TryGetValue(sid, out var l)
                ? l : "#" + sid;

        if (cell.SizeVariant != -1)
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

    private string ScopeLabel(CardScope scope) => scope switch
    {
        CardScope.Global => "All maps (Global)",
        CardScope.Map => "Single map",
        CardScope.MultiMap => "Multiple maps",
        _ => "Unknown",
    };

    /// <summary>Create a UI GameObject with a RectTransform and optional parent.</summary>
    private static GameObject NewUI(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        go.AddComponent<RectTransform>();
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

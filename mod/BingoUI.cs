using System;
using System.Collections.Generic;
using System.Linq;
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

    // Clickables registered as GameObject -> Action. Checked via EventSystem raycast in BingoMod.OnUpdate.
    private readonly List<(GameObject go, Action onClick)> _clickables = new();

    public BingoUI()
    {
        _root = new GameObject("FH_Bingo_Overlay");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        CreateRoot();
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
            foreach (Transform child in _root.transform)
                UnityEngine.Object.Destroy(child.gameObject);
        }
        _canvas = null;
        _grid = null;
        _clickables.Clear();
        CreateRoot();
        RenderCard();
    }

    private void CreateRoot()
    {
        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;

        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var raycaster = _root.AddComponent<GraphicRaycaster>();

        var panel = new GameObject("CardPanel");
        panel.transform.SetParent(_root.transform, false);
        var panelImg = panel.AddComponent<Image>();
        panelImg.color = new Color(0.05f, 0.07f, 0.09f, 0.95f);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var layout = new GameObject("CardLayout");
        layout.transform.SetParent(panel.transform, false);
        var vl = layout.AddComponent<VerticalLayoutGroup>();
        vl.childAlignment = TextAnchor.MiddleCenter;
        vl.childForceExpandWidth = false;
        vl.childForceExpandHeight = false;
        vl.padding = new RectOffset(Pad, Pad, Pad, Pad);
        vl.spacing = 16;
        var lrt = layout.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0.5f, 0.5f);
        lrt.anchorMax = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = Vector2.zero;

        // Title
        var titleGo = new GameObject("Title");
        titleGo.transform.SetParent(layout.transform, false);
        var titleTxt = titleGo.AddComponent<Text>();
        titleTxt.text = "FH_Bingo — " + _card.Size + "×" + _card.Size + " · Seed " + _card.Seed;
        titleTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        titleTxt.fontSize = 24;
        titleTxt.alignment = TextAnchor.MiddleCenter;
        titleTxt.color = Color.white;
        var trt = titleGo.GetComponent<RectTransform>();
        trt.sizeDelta = new Vector2(400, 40);

        // Scope label
        var scopeGo = new GameObject("Scope");
        scopeGo.transform.SetParent(layout.transform, false);
        var scopeTxt = scopeGo.AddComponent<Text>();
        scopeTxt.text = ScopeLabel(_card.Scope);
        scopeTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        scopeTxt.fontSize = 16;
        scopeTxt.alignment = TextAnchor.MiddleCenter;
        scopeTxt.color = new Color(0.7f, 0.75f, 0.8f);
        var srt = scopeGo.GetComponent<RectTransform>();
        srt.sizeDelta = new Vector2(400, 24);

        // Grid
        _grid = new GameObject("Grid").AddComponent<GridLayoutGroup>();
        _grid.transform.SetParent(layout.transform, false);
        _grid.cellSize = new Vector2(CellSize, CellSize);
        _grid.spacing = new Vector2(4, 4);
        _grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        _grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        _grid.childAlignment = TextAnchor.MiddleCenter;
        var grt = _grid.GetComponent<RectTransform>();
        grt.sizeDelta = new Vector2(_card.Size * CellSize + (_card.Size - 1) * 4,
                                     _card.Size * CellSize + (_card.Size - 1) * 4);
    }

    private void RenderCard()
    {
        if (_grid == null) return;

        // Clear existing cells
        foreach (Transform child in _grid.transform)
            UnityEngine.Object.Destroy(child.gameObject);

        foreach (var cell in _card.Cells.OrderBy(c => c.Index))
        {
            var cellGo = new GameObject("Cell_" + cell.Index);
            cellGo.transform.SetParent(_grid.transform, false);

            var img = cellGo.AddComponent<Image>();
            img.color = cell.IsFree ? new Color(0.12f, 0.43f, 0.92f, 1f)
                : cell.Marked ? new Color(0.14f, 0.53f, 0.21f, 1f)
                : new Color(0.08f, 0.11f, 0.13f, 1f);

            var crt = cellGo.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(CellSize - 8, CellSize - 8);

            // Label
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(cellGo.transform, false);
            var labelTxt = labelGo.AddComponent<Text>();
            labelTxt.text = CellLabel(cell);
            labelTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelTxt.fontSize = 11;
            labelTxt.alignment = TextAnchor.MiddleCenter;
            labelTxt.color = Color.white;
            labelTxt.resizeTextForBestFit = true;
            labelTxt.resizeTextMinSize = 8;
            labelTxt.resizeTextMaxSize = 14;
            var lrt = labelGo.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;

            // Mark indicator (✓)
            if (cell.Marked && !cell.IsFree)
            {
                var markGo = new GameObject("Mark");
                markGo.transform.SetParent(cellGo.transform, false);
                var markTxt = markGo.AddComponent<Text>();
                markTxt.text = "✓";
                markTxt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                markTxt.fontSize = 24;
                markTxt.alignment = TextAnchor.MiddleRight;
                markTxt.color = Color.white;
                var mrt = markGo.GetComponent<RectTransform>();
                mrt.anchorMin = Vector2.zero;
                mrt.anchorMax = Vector2.one;
                mrt.offsetMin = new Vector2(-4, 0);
                mrt.offsetMax = Vector2.zero;
            }

            // Click to toggle — register cell GameObject for click detection via EventSystem raycast
            var idx = cell.Index;
            RegisterClickable(cellGo, () =>
            {
                UnityEngine.Debug.Log("[FH_BingoMod] Cell " + idx + " clicked");
            });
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
}

using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FH_BingoMod;

/// <summary>
/// Classic bingo card overlay.
/// B-I-N-G-O headers above columns, fish names + pictures by default,
/// FREE center cell (blue), marked cells green with ✓,
/// win-line gold border highlights.
/// </summary>
public class BingoUI
{
    private const int CellSize = 100;
    private const int HeaderHeight = 34;
    private const int Pad = 16;

    private GameObject _root;
    private Canvas _canvas;
    private bool _visible = false;

    private BingoCard _card = new() { Size = 5, Scope = CardScope.Global, Seed = 0, Cells = new() };
    private Dictionary<int, string> _fishNames = new();
    private Dictionary<int, string> _fishLatin = new();
    private Dictionary<int, string> _mapNames = new();
    private Dictionary<int, Sprite> _fishSprites = new();
    private bool _useLatin = false;
    private bool _hideImages = false;

    private Action<int> _onCellClick = null;

    private readonly List<(GameObject go, Action onClick)> _clickables = new();
    private HashSet<int> _completedLines = new();

    private GameObject _panel;
    private GameObject _headerRow;
    private GameObject _grid;

    // Card scale multiplier — user can resize in-game, persisted to settings
    private float _cardScale = 1.0f;

    public BingoUI()
    {
        _root = new GameObject("FH_Bingo_Overlay");
        EnsureComponent<RectTransform>(_root);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        CreateRoot();
    }

    /// <summary>Set the card scale multiplier (from settings). Rebuilds the card.</summary>
    public void SetCardScale(float scale)
    {
        _cardScale = Mathf.Clamp(scale, 0.5f, 2.0f);
        Rebuild();
        var w = _card.Size * CellSize * _cardScale + Pad * 2 * _cardScale + 40 * _cardScale;
        var h = _card.Size * CellSize * _cardScale + HeaderHeight * _cardScale + Pad * 2 * _cardScale + 90 * _cardScale;
        UnityEngine.Debug.Log("[FH_BingoMod] Card resized: scale=" + _cardScale.ToString("0.00") + " approx_size=" + w.ToString("0") + "x" + h.ToString("0"));
    }

    /// <summary>Get the current card scale multiplier.</summary>
    public float GetCardScale() => _cardScale;

    private static T EnsureComponent<T>(GameObject go) where T : Component
    {
        var comp = go.GetComponent<T>();
        if (comp == null) comp = go.AddComponent<T>();
        return comp;
    }

    public void SetCellClickHandler(Action<int> onCellClick) => _onCellClick = onCellClick;

    public void SetCatalogData(Dictionary<int, string> fishNames, Dictionary<int, string> fishLatin, Dictionary<int, string> mapNames)
    {
        _fishNames = fishNames;
        _fishLatin = fishLatin;
        _mapNames = mapNames;
    }

    public void SetUseLatin(bool useLatin) { _useLatin = useLatin; Rebuild(); }
    public void SetHideImages(bool hideImages) { _hideImages = hideImages; Rebuild(); }
    public void SetFishSprites(Dictionary<int, Sprite> sprites) { _fishSprites = sprites; Rebuild(); }
    public void SetCompletedLines(HashSet<int> completedLines) { _completedLines = completedLines; Rebuild(); }

    public void ToggleVisible() => SetVisible(!_visible);
    public void SetVisible(bool visible) { _visible = visible; if (_root != null) _root.SetActive(visible); }
    public bool IsVisible => _visible;

    public void DestroyRoot()
    {
        if (_root != null) { UnityEngine.Object.Destroy(_root); _root = null; }
    }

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
                    if (go == pair.go) { pair.onClick?.Invoke(); return; }
                }
                go = go.transform.parent?.gameObject;
            }
        }
    }

    public void RegisterClickable(GameObject go, Action onClick) => _clickables.Add((go, onClick));

    public void SetCard(BingoCard card, Dictionary<int, string> fishNames, Dictionary<int, string> fishLatin, Dictionary<int, string> mapNames)
    {
        _card = card;
        _fishNames = fishNames;
        _fishLatin = fishLatin;
        _mapNames = mapNames;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_root == null) return;
        int childCount = _root.transform.childCount;
        for (int i = childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(_root.transform.GetChild(i).gameObject);
        _clickables.Clear();
        _panel = null; _headerRow = null; _grid = null;
        CreateRoot();
        RenderCard();
    }

    private void CreateRoot()
    {
        _canvas = EnsureComponent<Canvas>(_root);
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;
        EnsureComponent<CanvasScaler>(_root);
        EnsureComponent<GraphicRaycaster>(_root);

        var s = _cardScale;

        // Contrasted border behind panel (gold)
        var border = NewUI("Border", _root.transform);
        var borderImg = EnsureComponent<Image>(border);
        borderImg.color = new Color(0.9f, 0.8f, 0.2f, 1f);
        SetRect(border, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero,
            sizeDelta: new Vector2((_card.Size * CellSize + Pad * 2 + 40) * s, (_card.Size * CellSize + HeaderHeight + Pad * 2 + 90) * s));

        // Background panel (renders on top of border)
        _panel = NewUI("Panel", _root.transform);
        var pImg = EnsureComponent<Image>(_panel);
        pImg.color = new Color(0.06f, 0.08f, 0.10f, 0.97f);
        SetRect(_panel, anchorMin: new Vector2(0.5f, 0.5f), anchorMax: new Vector2(0.5f, 0.5f),
            anchoredPos: Vector2.zero,
            sizeDelta: new Vector2((_card.Size * CellSize + Pad * 2 + 20) * s, (_card.Size * CellSize + HeaderHeight + Pad * 2 + 70) * s));

        // Title bar
        var title = NewUI("Title", _panel.transform);
        var tTxt = EnsureComponent<Text>(title);
        tTxt.text = "FH Bingo";
        tTxt.font = GetFont();
        tTxt.fontSize = (int)(24 * s);
        tTxt.alignment = TextAnchor.MiddleCenter;
        tTxt.color = Color.white;
        SetRect(title, anchorMin: new Vector2(0, 1), anchorMax: new Vector2(1, 1),
            offsetMin: new Vector2((int)(10 * s), (int)(10 * s)), offsetMax: new Vector2(0, -(int)((10 + HeaderHeight) * s)));

        // B-I-N-G-O header row
        _headerRow = NewUI("HeaderRow", _panel.transform);
        var hLayout = EnsureComponent<HorizontalLayoutGroup>(_headerRow);
        hLayout.childAlignment = TextAnchor.MiddleCenter;
        hLayout.childForceExpandWidth = true;
        hLayout.childForceExpandHeight = false;
        hLayout.spacing = (int)(4 * s);
        SetRect(_headerRow, anchorMin: new Vector2(0, 1), anchorMax: new Vector2(1, 1),
            offsetMin: new Vector2((int)(Pad * s), -(int)((10 + HeaderHeight * 2) * s)), offsetMax: new Vector2(-(int)(Pad * s), -(int)((10 + HeaderHeight) * s)));

        var letters = new[] { "B", "I", "N", "G", "O" };
        for (int col = 0; col < _card.Size; col++)
        {
            var letter = col < letters.Length ? letters[col] : (col + 1).ToString();
            var go = NewUI("H_" + letter, _headerRow.transform);
            var txt = EnsureComponent<Text>(go);
            txt.text = letter;
            txt.font = GetFont();
            txt.fontSize = (int)(22 * s);
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = new Color(0.9f, 0.8f, 0.2f);
            SetRect(go, sizeDelta: new Vector2((int)(CellSize * s), (int)(HeaderHeight * s)));
        }

        // Grid
        _grid = NewUI("Grid", _panel.transform);
        var grid = EnsureComponent<GridLayoutGroup>(_grid);
        grid.cellSize = new Vector2(CellSize * s, CellSize * s);
        grid.spacing = new Vector2(4 * s, 4 * s);
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.childAlignment = TextAnchor.MiddleCenter;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = _card.Size;
        SetRect(_grid, anchorMin: new Vector2(0, 1), anchorMax: new Vector2(1, 1),
            offsetMin: new Vector2((int)(Pad * s), -(int)((10 + HeaderHeight * 2 + CellSize * _card.Size + 4 * (_card.Size - 1) + 10) * s)),
            offsetMax: new Vector2(-(int)(Pad * s), -(int)((10 + HeaderHeight * 2 + 10) * s)));

        // Bottom controls — resize buttons + hint
        var ctrlRow = NewUI("CtrlRow", _panel.transform);
        var crl = EnsureComponent<HorizontalLayoutGroup>(ctrlRow);
        crl.childAlignment = TextAnchor.MiddleCenter;
        crl.childForceExpandWidth = false;
        crl.childForceExpandHeight = false;
        crl.spacing = (int)(8 * s);
        SetRect(ctrlRow, anchorMin: new Vector2(0, 0), anchorMax: new Vector2(1, 0),
            offsetMin: new Vector2((int)(Pad * s), (int)(8 * s)), offsetMax: new Vector2(-(int)(Pad * s), (int)(24 * s)));

        var minusBtn = NewUI("MinusBtn", ctrlRow.transform);
        var mImg = EnsureComponent<Image>(minusBtn);
        mImg.color = new Color(0.2f, 0.45f, 0.8f, 1f);
        SetRect(minusBtn, sizeDelta: new Vector2((int)(24 * s), (int)(24 * s)));
        EnsureComponent<LayoutElement>(minusBtn);
        var mTxtGo = NewUI("Text", minusBtn.transform);
        var mTxt = EnsureComponent<Text>(mTxtGo);
        mTxt.text = "−";
        mTxt.font = GetFont();
        mTxt.fontSize = (int)(16 * s);
        mTxt.alignment = TextAnchor.MiddleCenter;
        mTxt.color = Color.white;
        SetRect(mTxtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);
        RegisterClickable(minusBtn, () =>
        {
            _cardScale = Mathf.Clamp(_cardScale - 0.1f, 0.5f, 2.0f);
            Rebuild();
        });

        var scaleTxtGo = NewUI("ScaleText", ctrlRow.transform);
        var scaleTxt = EnsureComponent<Text>(scaleTxtGo);
        scaleTxt.text = "Scale: " + _cardScale.ToString("0.0") + "x";
        scaleTxt.font = GetFont();
        scaleTxt.fontSize = (int)(12 * s);
        scaleTxt.alignment = TextAnchor.MiddleCenter;
        scaleTxt.color = new Color(0.6f, 0.65f, 0.7f);
        SetRect(scaleTxtGo, sizeDelta: new Vector2((int)(100 * s), (int)(24 * s)));

        var plusBtn = NewUI("PlusBtn", ctrlRow.transform);
        var plusImg = EnsureComponent<Image>(plusBtn);
        plusImg.color = new Color(0.2f, 0.45f, 0.8f, 1f);
        SetRect(plusBtn, sizeDelta: new Vector2((int)(24 * s), (int)(24 * s)));
        EnsureComponent<LayoutElement>(plusBtn);
        var pTxtGo = NewUI("Text", plusBtn.transform);
        var pTxt = EnsureComponent<Text>(pTxtGo);
        pTxt.text = "+";
        pTxt.font = GetFont();
        pTxt.fontSize = (int)(16 * s);
        pTxt.alignment = TextAnchor.MiddleCenter;
        pTxt.color = Color.white;
        SetRect(pTxtGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);
        RegisterClickable(plusBtn, () =>
        {
            _cardScale = Mathf.Clamp(_cardScale + 0.1f, 0.5f, 2.0f);
            Rebuild();
        });
    }

    private void RenderCard()
    {
        if (_grid == null) return;
        var font = GetFont();
        var s = _cardScale;

        int childCount = _grid.transform.childCount;
        for (int i = childCount - 1; i >= 0; i--)
            UnityEngine.Object.Destroy(_grid.transform.GetChild(i).gameObject);

        foreach (var cell in _card.Cells.OrderBy(c => c.Index))
        {
            var cellGo = NewUI("Cell_" + cell.Index, _grid.transform);
            var img = EnsureComponent<Image>(cellGo);
            img.color = cell.IsFree ? new Color(0.2f, 0.45f, 0.8f, 1f)
                : cell.Marked ? new Color(0.14f, 0.53f, 0.21f, 1f)
                : new Color(0.10f, 0.13f, 0.16f, 1f);
            SetRect(cellGo, sizeDelta: new Vector2((CellSize - 6) * s, (CellSize - 6) * s));

            // Fish picture
            if (!_hideImages && _fishSprites.TryGetValue(cell.SpeciesId, out var sprite))
            {
                var picGo = NewUI("Pic", cellGo.transform);
                var pic = EnsureComponent<Image>(picGo);
                pic.sprite = sprite;
                pic.preserveAspect = true;
                pic.color = cell.Marked ? new Color(0.6f, 0.6f, 0.6f, 1f) : Color.white;
                SetRect(picGo, anchorMin: new Vector2(0.15f, 0.25f), anchorMax: new Vector2(0.85f, 0.62f));
            }

            // Name label (below picture)
            var labelGo = NewUI("Label", cellGo.transform);
            var label = EnsureComponent<Text>(labelGo);
            label.text = CellLabel(cell);
            label.font = font;
            label.fontSize = (int)(10 * s);
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = (int)(7 * s);
            label.resizeTextMaxSize = (int)(12 * s);
            SetRect(labelGo, anchorMin: new Vector2(0, 0.66f), anchorMax: new Vector2(1, 1.0f), offsetMin: Vector2.zero, offsetMax: Vector2.zero);

            // Mark ✓
            if (cell.Marked && !cell.IsFree)
            {
                var markGo = NewUI("Mark", cellGo.transform);
                var mTxt = EnsureComponent<Text>(markGo);
                mTxt.text = "✓";
                mTxt.font = font;
                mTxt.fontSize = (int)(20 * s);
                mTxt.alignment = TextAnchor.MiddleCenter;
                mTxt.color = Color.yellow;
                SetRect(markGo, anchorMin: Vector2.zero, anchorMax: new Vector2(0.5f, 0.5f), offsetMin: new Vector2(3, 3), offsetMax: new Vector2(-3, -3));
            }

            // Win highlight
            if (_completedLines.Contains(cell.Index))
            {
                var hlGo = NewUI("Highlight", cellGo.transform);
                var hl = EnsureComponent<Image>(hlGo);
                hl.color = new Color(1f, 0.8f, 0f, 0.35f);
                SetRect(hlGo, anchorMin: Vector2.zero, anchorMax: Vector2.one, offsetMin: Vector2.zero, offsetMax: Vector2.zero);
                hlGo.transform.SetAsFirstSibling();
            }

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
            if (_fishLatin.TryGetValue(sid, out var ln)) name = ln;
            else if (_fishNames.TryGetValue(sid, out var cn)) name = cn;
            else name = "#" + sid;
        }
        else
        {
            if (_fishNames.TryGetValue(sid, out var cn)) name = cn;
            else if (_fishLatin.TryGetValue(sid, out var ln)) name = ln;
            else name = "#" + sid;
        }

        if (cell.SizeVariant != -1 && !_hideImages)
        {
            var sz = cell.SizeVariant switch
            {
                0 => "Tiny", 1 => "Small", 2 => "Medium", 3 => "Large", 4 => "Trophy", _ => ""
            };
            if (!string.IsNullOrEmpty(sz)) name += " (" + sz + ")";
        }

        return name;
    }

    private Font GetFont() => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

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
        var rt = go.GetComponent<RectTransform>();
        if (anchorMin.HasValue) rt.anchorMin = anchorMin.Value;
        if (anchorMax.HasValue) rt.anchorMax = anchorMax.Value;
        if (anchoredPos.HasValue) rt.anchoredPosition = anchoredPos.Value;
        if (sizeDelta.HasValue) rt.sizeDelta = sizeDelta.Value;
        if (offsetMin.HasValue) rt.offsetMin = offsetMin.Value;
        if (offsetMax.HasValue) rt.offsetMax = offsetMax.Value;
    }
}

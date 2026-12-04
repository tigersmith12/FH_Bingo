using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(FH_BingoMod.BingoMod), "FH_BingoMod", "1.0.0", "tigersmith12")]

namespace FH_BingoMod;

public class BingoMod : MelonMod
{
    private const string SettingsFileName = "fh_bingo_mod_settings.json";

    private BingoUI _ui;
    private SettingsUI _settingsUI;
    private BingoCard _card = new() { Size = 5, Scope = CardScope.Global, Seed = 0, Cells = new() };
    private Dictionary<int, string> _fishNames = new();
    private Dictionary<int, string> _fishLatin = new();
    private Dictionary<int, string> _mapNames = new();
    private Dictionary<int, int> _gameIdToCatalogId = new(); // gameId → catalog species id
    private Dictionary<int, int> _mapIdToCatalogId = new();  // gameId → catalog map id
    private Dictionary<int, HashSet<int>> _mapFishIds = new(); // mapCatalogId → fishCatalogIds available there

    private ModSettings _settings = new();
    private bool _settingsFileExisted;
    private bool _firstRunPending;
    private int _framesSinceInit;
    private DateTime _lastDraftScan = DateTime.MinValue;
    private readonly TimeSpan _scanInterval = TimeSpan.FromSeconds(5);

    // Win detection
    private HashSet<int> _completedLines = new();

    public override void OnInitializeMelon()
    {
        base.OnInitializeMelon();

        // Detect if settings file already exists (first-run check)
        var settingsPath = Path.Combine(GetModSettingsDirectory(), SettingsFileName);
        _settingsFileExisted = File.Exists(settingsPath);

        try
        {
            LoadSettings();
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("[FH_BingoMod] Failed to load settings: " + ex.Message);
        }

        // Initialize settings UI (do not show yet — wait for game to finish loading)
        try
        {
            _settingsUI = new SettingsUI(this, _settings);
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("[FH_BingoMod] Failed to create SettingsUI: " + ex);
            _settingsUI = null;
        }

        // Flag first-run popup to show after the game scene is loaded
        if (!_settingsFileExisted)
        {
            _firstRunPending = true;
            LoggerInstance.Msg("[FH_BingoMod] First run detected — settings popup will open after game loads.");
        }

        // Hook input coroutine
        MelonCoroutines.Start(InputRoutine());

        // Load catalog data from FisherHUB cache (gameId→catalogId, fish/map names)
        LoadCatalogData();

        // Create always-visible cog wheel button for settings
        CreateCogButton();
        // _settingsUI.AddCogButton() removed — cog is now created by BingoMod.CreateCogButton()

        // Start auto-mark scan if enabled
        if (_settings.AutoMarkEnabled)
            MelonCoroutines.Start(DraftWatchRoutine());

        LoggerInstance.Msg("[FH_BingoMod] Initialized. Press " + _settings.ToggleKey + " to toggle the bingo card, click ⚙️ for settings.");
    }

    public override void OnUpdate()
    {
        base.OnUpdate();

        // Ensure EventSystem exists each frame (scene changes can destroy it)
        if (UnityEngine.Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            UnityEngine.Object.DontDestroyOnLoad(esGo);
        }

        // Show first-run settings popup once the game has finished loading
        if (_firstRunPending && _settingsUI != null && _framesSinceInit > 300)
        {
            _firstRunPending = false;
            _settingsUI.SetVisible(true);
            LoggerInstance.Msg("[FH_BingoMod] First run — settings popup opened. Configure and press Save.");
        }

        // Escape closes settings (if open)
        if (Input.GetKeyDown(KeyCode.Escape) && _settingsUI != null && _settingsUI.IsVisible)
        {
            _settingsUI.SetVisible(false);
            LoggerInstance.Msg("[FH_BingoMod] Settings closed.");
        }

        _framesSinceInit++;

        // Toggle key — only if settings is not open
        if (Input.GetKeyDown(_settings.ToggleKey) && (_settingsUI == null || !_settingsUI.IsVisible))
        {
            EnsureUI();
            if (_ui != null)
                _ui.ToggleVisible();
            bool visible = _ui != null && _ui.IsVisible;
            LoggerInstance.Msg("[FH_BingoMod] Bingo card " + (visible ? "shown" : "hidden"));
        }

        // Poll UI clicks (SettingsUI buttons/cog, BingoUI cells) — no custom MonoBehaviour needed
        if (_settingsUI != null)
            _settingsUI.CheckClicks();
        if (_ui != null)
            _ui.CheckClicks();

        // Periodic draft scan
        if (_settings.AutoMarkEnabled && DateTime.UtcNow - _lastDraftScan >= _scanInterval)
        {
            _lastDraftScan = DateTime.UtcNow;
            ScanDrafts();
        }
    }

    private System.Collections.IEnumerator InputRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(0.1f);
        }
    }

    private System.Collections.IEnumerator DraftWatchRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(5f);
            ScanDrafts();
        }
    }

    private void EnsureUI()
    {
        if (_ui != null) return;

        try
        {
            // BingoUI is a plain C# class (not MonoBehaviour), so instantiate directly
            // instead of AddComponent (which requires IL2CPP class registration).
            _ui = new BingoUI();
            _ui.SetCellClickHandler(ToggleCell);
            _ui.SetCardScale(_settings.CardScale);
            _ui.SetUseLatin(_settings.PreferLatin);
            _ui.SetHideImages(_settings.HideImages);
            _ui.SetCatalogData(_fishNames, _fishLatin, _mapNames);
            _ui.SetCard(_card, _fishNames, _fishLatin, _mapNames);
            _ui.SetCompletedLines(_completedLines);
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("[FH_BingoMod] Failed to create BingoUI: " + ex.Message);
            LoggerInstance.Error("[FH_BingoMod] Stack: " + ex.StackTrace);
        }
    }

    /// <summary>
    /// Toggle the marked state of a cell and rebuild the card UI.
    /// Called when a bingo card cell is clicked.
    /// </summary>
    private void ToggleCell(int cellIndex)
    {
        if (_card.Cells == null) return;

        var cell = _card.Cells.FirstOrDefault(c => c.Index == cellIndex);
        if (cell == null || cell.IsFree) return;

        cell.Marked = !cell.Marked;
        RebuildCard();
        CheckBingo();

        LoggerInstance.Msg("[FH_BingoMod] Cell " + cellIndex + " " + (cell.Marked ? "marked" : "unmarked"));
    }

    /// <summary>
    /// Rebuild the card with current settings and push to UI.
    /// </summary>
    public void RebuildCard()
    {
        var seed = string.IsNullOrEmpty(_settings.Seed)
            ? (uint)UnityEngine.Random.Range(1, int.MaxValue)
            : SeedHash(_settings.Seed);

        var pool = BuildPool(_settings.ScopeKind, _settings.MapId, _settings.SelectedMapIds,
            _settings.IncludeSizes, _gameIdToCatalogId);

        var required = CardGenerator.RequiredSpeciesCount(_settings.Size);
        if (pool.Count < required)
        {
            LoggerInstance.Warning("[FH_BingoMod] Catalog pool empty (" + pool.Count + "/" + required +
                ") — using placeholder IDs. Load catalog cache or scan drafts first.");
            var placeholders = new List<int>(pool);
            int nextPlaceholder = 100000;
            while (placeholders.Count < required)
                placeholders.Add(nextPlaceholder++);
            pool = placeholders;
        }

        var card = CardGenerator.GenerateCard(_settings.Size, pool, seed, _settings.ScopeKind);
        _card = card;
        _completedLines.Clear();

        if (_ui != null)
        {
            _ui.SetCard(card, _fishNames, _fishLatin, _mapNames);
            _ui.SetUseLatin(_settings.PreferLatin);
            _ui.SetHideImages(_settings.HideImages);
            _ui.SetCompletedLines(_completedLines);
        }

        LoggerInstance.Msg("[FH_BingoMod] New card generated: " + _settings.Size + "×" + _settings.Size);
    }

    /// <summary>
    /// Scan the drafts folder and auto-mark matching cells.
    /// </summary>
    public void ScanDrafts()
    {
        if (string.IsNullOrWhiteSpace(_settings.DraftsFolderPath)) return;

        var catches = CatchWatcher.ReadDraftsFromFolder(_settings.DraftsFolderPath);

        // Refresh map→fish relationships from newly scanned drafts
        UpdateMapFishFromCatches(catches);

        var (resolved, unresolved) = CatchWatcher.ResolveCatches(catches, _gameIdToCatalogId);

        var caughtIds = new HashSet<int>(resolved.ConvertAll(c => c.CatalogId));
        var (newCard, marked) = CardGenerator.AutoMarkCells(_card, caughtIds);

        if (marked > 0)
        {
            _card = newCard;
            if (_ui != null)
                _ui.SetCard(_card, _fishNames, _fishLatin, _mapNames);
            CheckBingo();
            LoggerInstance.Msg("[FH_BingoMod] Auto-marked " + marked + " cells from " + resolved.Count + " drafts.");
        }

        if (unresolved.Count > 0)
            LoggerInstance.Warning("[FH_BingoMod] " + unresolved.Count + " fish not in catalog: " + string.Join(", ", unresolved));
    }

    /// <summary>
    /// Check for completed bingo lines and highlight them.
    /// </summary>
    private void CheckBingo()
    {
        var newLines = CardGenerator.GetCompletedLines(_card);
        _completedLines.Clear();

        foreach (var line in newLines)
        {
            foreach (var idx in line)
                _completedLines.Add(idx);
        }

        if (_ui != null)
            _ui.SetCompletedLines(_completedLines);

        if (newLines.Count > 0)
        {
            LoggerInstance.Msg("[FH_BingoMod] BINGO! " + newLines.Count + " line(s) completed!");
        }
    }

    /// <summary>
    /// Build the fish pool for the given scope.
    /// </summary>
    private List<int> BuildPool(CardScope scope, int mapId, List<int> selectedMapIds,
        bool includeSizes, Dictionary<int, int> gameIdToCatalogId)
    {
        var catalogFishIds = new List<int>(gameIdToCatalogId.Values);

        var pool = scope switch
        {
            CardScope.Global => catalogFishIds,
            CardScope.Map => FilterByMap(mapId, catalogFishIds),
            CardScope.MultiMap => FilterByMaps(selectedMapIds, catalogFishIds),
            _ => catalogFishIds,
        };

        if (includeSizes)
        {
            // Each species appears 5 times (Tiny..Trophy variants)
            var expanded = new List<int>();
            foreach (var id in pool)
                for (int v = 0; v < 5; v++) expanded.Add(id);
            return expanded;
        }

        return pool;
    }

    private List<int> FilterByMap(int mapId, List<int> allFish)
    {
        if (!_mapIdToCatalogId.TryGetValue(mapId, out var mapCatalogId)) return allFish;
        if (!_mapFishIds.TryGetValue(mapCatalogId, out var fishSet)) return allFish;

        return allFish.Where(id => fishSet.Contains(id)).ToList();
    }

    private List<int> FilterByMaps(List<int> mapIds, List<int> allFish)
    {
        var validFish = new HashSet<int>();
        foreach (var mapId in mapIds)
        {
            if (!_mapIdToCatalogId.TryGetValue(mapId, out var mapCatalogId)) continue;
            if (!_mapFishIds.TryGetValue(mapCatalogId, out var fishSet)) continue;
            foreach (var id in fishSet) validFish.Add(id);
        }

        return allFish.Where(id => validFish.Contains(id)).ToList();
    }

    /// <summary>
    /// Load catalog data from FisherHUB catalog cache files.
    /// Builds gameId→catalogId lookups, map gameId→catalogId lookups,
    /// and name dictionaries for fish and maps.
    /// Also pre-scans drafts to build map→fish relationships before building the card.
    /// </summary>
    private void LoadCatalogData()
    {
        var cacheDir = Path.Combine(GetModSettingsDirectory(), "catalog-cache");
        if (!Directory.Exists(cacheDir))
        {
            LoggerInstance.Warning("[FH_BingoMod] Catalog cache directory not found: " + cacheDir);
            return;
        }

        var cacheFiles = Directory.GetFiles(cacheDir, "*.json");
        LoggerInstance.Msg("[FH_BingoMod] Catalog cache dir found: " + cacheDir + " — " + cacheFiles.Length + " json files.");

        var gameIdToCatalogId = new Dictionary<int, int>();
        var mapIdToCatalogId = new Dictionary<int, int>();
        var fishNames = new Dictionary<int, string>();
        var mapNames = new Dictionary<int, string>();

        foreach (var file in cacheFiles)
        {
            try
            {
                var json = File.ReadAllText(file);
                var data = MiniJson.Decode(json) as Dictionary<string, object>;
                if (data == null)
                {
                    LoggerInstance.Warning("[FH_BingoMod] Failed to decode JSON from: " + file);
                    continue;
                }
                // Catalog cache has structure: { document: { mappings: [...] } }
                var documentObj = data.TryGetValue("document", out var docObj)
                    ? docObj as Dictionary<string, object>
                    : null;
                if (documentObj == null)
                {
                    LoggerInstance.Warning("[FH_BingoMod] No 'document' key in: " + file);
                    continue;
                }
                if (!documentObj.TryGetValue("mappings", out var mappingsObj))
                {
                    LoggerInstance.Warning("[FH_BingoMod] No 'document.mappings' key in: " + file);
                    continue;
                }

                var mappings = mappingsObj as List<object>;
                if (mappings == null) continue;

                foreach (var mappingObj in mappings)
                {
                    var map = mappingObj as Dictionary<string, object>;
                    if (map == null) continue;

                    var ns = map["namespace"] as string;
                    var gameName = map["gameName"] as string;
                    var siteIdObj = map["siteId"];

                    // gameId can be string or number in JSON
                    int gameId;
                    var gameIdRaw = map["gameId"];
                    if (gameIdRaw is string gameIdStr)
                    {
                        if (!int.TryParse(gameIdStr, out gameId)) continue;
                    }
                    else if (gameIdRaw is double gameIdDbl)
                    {
                        gameId = (int)gameIdDbl;
                    }
                    else if (gameIdRaw is int gameIdInt)
                    {
                        gameId = gameIdInt;
                    }
                    else
                    {
                        continue;
                    }

                    int catalogId = gameId; // fallback to gameId when siteId is null
                    if (siteIdObj != null)
                    {
                        if (siteIdObj is long siteIdLong) catalogId = (int)siteIdLong;
                        else if (siteIdObj is double siteIdDouble) catalogId = (int)siteIdDouble;
                        else if (int.TryParse(siteIdObj.ToString(), out var siteIdInt)) catalogId = siteIdInt;
                    }

                    if (ns == "fish")
                    {
                        gameIdToCatalogId[gameId] = catalogId;
                        if (!string.IsNullOrEmpty(gameName) && !fishNames.ContainsKey(catalogId))
                            fishNames[catalogId] = gameName;
                    }
                    else if (ns == "map")
                    {
                        mapIdToCatalogId[gameId] = catalogId;
                        if (!string.IsNullOrEmpty(gameName) && !mapNames.ContainsKey(catalogId))
                            mapNames[catalogId] = gameName;
                    }
                }
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning("[FH_BingoMod] Failed to read catalog cache " + file + ": " + ex.Message);
            }
        }

        LoggerInstance.Msg("[FH_BingoMod] Catalog parsed: " + gameIdToCatalogId.Count + " fish, " + mapIdToCatalogId.Count + " maps.");

        _mapIdToCatalogId = mapIdToCatalogId;
        _gameIdToCatalogId = gameIdToCatalogId;

        // Pre-scan drafts to build map→fish relationships before building the card
        ScanDraftsForMapFish();

        // Store catalog data; passed to BingoUI when it's created in EnsureUI()
        _fishNames = fishNames;
        _fishLatin = new Dictionary<int, string>();
        _mapNames = mapNames;
        LoggerInstance.Msg("[FH_BingoMod] Catalog loaded: " + gameIdToCatalogId.Count + " fish mappings, " + mapNames.Count + " map mappings, " + _mapFishIds.Count + " maps with fish data.");

        // Debug: log first 20 mapped gameIds for troubleshooting
        var sample = gameIdToCatalogId.Keys.OrderBy(k => k).Take(20).ToList();
        LoggerInstance.Msg("[FH_BingoMod] Sample gameId→catalogId: " + string.Join(", ", sample));
    }

    /// <summary>
    /// Scan existing drafts to build map→fish catalog id relationships.
    /// Each draft contains both a map and a fish, so we can learn which
    /// species are available on which map.
    /// </summary>
    private void ScanDraftsForMapFish()
    {
        if (string.IsNullOrWhiteSpace(_settings.DraftsFolderPath)) return;

        var catches = CatchWatcher.ReadDraftsFromFolder(_settings.DraftsFolderPath);
        UpdateMapFishFromCatches(catches);
    }

    /// <summary>
    /// Update the _mapFishIds lookup from a list of parsed draft catches.
    /// Records which catalog species have been caught on which catalog map.
    /// </summary>
    private void UpdateMapFishFromCatches(List<DraftCatch> catches)
    {
        foreach (var c in catches)
        {
            if (!_gameIdToCatalogId.TryGetValue(c.GameId, out var fishCatalogId)) continue;
            if (c.MapId <= 0) continue;
            if (!_mapIdToCatalogId.TryGetValue(c.MapId, out var mapCatalogId)) continue;

            if (!_mapFishIds.TryGetValue(mapCatalogId, out var fishSet))
            {
                fishSet = new HashSet<int>();
                _mapFishIds[mapCatalogId] = fishSet;
            }
            fishSet.Add(fishCatalogId);
        }
    }

    private static uint SeedHash(string input)
    {
        uint hash = 2166136261;
        foreach (var c in input)
        {
            hash ^= c;
            hash *= 16777619;
        }
        return hash;
    }

    private void LoadSettings()
    {
        var path = Path.Combine(GetModSettingsDirectory(), SettingsFileName);
        if (!File.Exists(path)) return;

        var json = File.ReadAllText(path);
        var obj = MiniJson.Decode(json) as Dictionary<string, object>;
        if (obj == null) return;

        _settings = new ModSettings
        {
            ScopeKind = (CardScope)Enum.Parse(typeof(CardScope), GetStr(obj, "ScopeKind", "Global"), true),
            MapId = GetInt(obj, "MapId", 0),
            SelectedMapIds = GetIntList(obj, "SelectedMapIds"),
            Size = GetInt(obj, "Size", 5),
            IncludeSizes = GetBool(obj, "IncludeSizes", false),
            PreferLatin = GetBool(obj, "PreferLatin", false),
            HideImages = GetBool(obj, "HideImages", false),
            Seed = GetStr(obj, "Seed", string.Empty),
            ToggleKey = (KeyCode)Enum.Parse(typeof(KeyCode), GetStr(obj, "ToggleKey", "F1"), true),
            DraftsFolderPath = string.IsNullOrWhiteSpace(GetStr(obj, "DraftsFolderPath", string.Empty))
                ? ModSettings.DefaultDraftsPath
                : GetStr(obj, "DraftsFolderPath", ModSettings.DefaultDraftsPath),
            AutoMarkEnabled = GetBool(obj, "AutoMarkEnabled", false),
            CardScale = GetFloat(obj, "CardScale", 1.0f),
        };
    }

    private static float GetFloat(Dictionary<string, object> d, string key, float def)
    {
        if (d.TryGetValue(key, out var v))
        {
            if (v is float f) return f;
            if (v is double dbl) return (float)dbl;
            if (v is int i) return (float)i;
        }
        return def;
    }

    private static string GetStr(Dictionary<string, object> d, string key, string def)
    {
        if (d.TryGetValue(key, out var v) && v is string s) return s;
        return def;
    }

    private static int GetInt(Dictionary<string, object> d, string key, int def)
    {
        if (d.TryGetValue(key, out var v))
        {
            if (v is int i) return i;
            if (v is double dbl) return (int)dbl;
        }
        return def;
    }

    private static bool GetBool(Dictionary<string, object> d, string key, bool def)
    {
        if (d.TryGetValue(key, out var v) && v is bool b) return b;
        return def;
    }

    private static List<int> GetIntList(Dictionary<string, object> d, string key)
    {
        var result = new List<int>();
        if (d.TryGetValue(key, out var v) && v is System.Collections.IList list)
        {
            foreach (var item in list)
            {
                if (item is int i) result.Add(i);
                else if (item is double dbl) result.Add((int)dbl);
            }
        }
        return result;
    }

    public void SaveSettings()
    {
        try
        {
            var dir = GetModSettingsDirectory();
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, SettingsFileName);

            var dto = new Dictionary<string, object>
            {
                ["ScopeKind"] = _settings.ScopeKind.ToString(),
                ["MapId"] = _settings.MapId,
                ["SelectedMapIds"] = _settings.SelectedMapIds ?? new List<int>(),
                ["Size"] = _settings.Size,
                ["IncludeSizes"] = _settings.IncludeSizes,
                ["PreferLatin"] = _settings.PreferLatin,
                ["HideImages"] = _settings.HideImages,
                ["Seed"] = _settings.Seed,
                ["ToggleKey"] = _settings.ToggleKey.ToString(),
                ["DraftsFolderPath"] = _settings.DraftsFolderPath,
                ["AutoMarkEnabled"] = _settings.AutoMarkEnabled,
                ["CardScale"] = _settings.CardScale,
            };

            var json = MiniJson.Encode(dto);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning("[FH_BingoMod] Failed to save settings: " + ex.Message);
        }
    }

    private static string GetModSettingsDirectory()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "FisherHUB", "Mod");
    }

    public override void OnApplicationQuit()
    {
        base.OnApplicationQuit();
        SaveSettings();
    }

    // ===== Cog wheel button (always visible top-right) =====

    private GameObject _cogButton;

    private void CreateCogButton()
    {
        try
        {
            var go = new GameObject("FH_Bingo_CogButton");
            UnityEngine.Object.DontDestroyOnLoad(go);

            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(1, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-20, -20);
            rt.sizeDelta = new Vector2(44, 44);

            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.color = new Color(0.2f, 0.45f, 0.8f, 1f);

            var txtGo = new GameObject("CogText");
            txtGo.AddComponent<RectTransform>();
            txtGo.transform.SetParent(go.transform, false);
            var txt = txtGo.AddComponent<UnityEngine.UI.Text>();
            txt.text = "⚙";
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 24;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            // Register click via SettingsUI's clickable system
            if (_settingsUI != null)
            {
                _settingsUI.RegisterCogClickable(go, () =>
                {
                    _settingsUI.ToggleVisible();
                });
            }

            _cogButton = go;
        }
        catch (Exception ex)
        {
            LoggerInstance.Error("[FH_BingoMod] Failed to create cog button: " + ex.Message);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(FH_Bingo.BingoMod), "FH Bingo", "0.1.0", "YourName")]
[assembly: MelonGame(null, null)]

namespace FH_Bingo
{
    /// <summary>
    /// FH Bingo overlay for Fisher Online (MelonLoader / Il2Cpp / net6).
    /// Press F1 to show or hide the in-game card.
    /// </summary>
    public class BingoMod : MelonMod
    {
        private const string SettingsFileName = "fh_bingo_mod_settings.json";

        private BingoUI _ui;
        private SettingsUI _settingsUI;
        private BingoCard _card;
        private uint _cardSeed = 12345;
        private readonly System.Random _seedRandom = new System.Random();
        private List<FishAsset> _fishAssets = new List<FishAsset>();
        private MapCatalog _mapCatalog;
        private List<GameLanguage> _languages = new List<GameLanguage>();
        private Dictionary<string, string> _interfaceStrings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private ModSettings _settings = new ModSettings();
        private bool _usingFallbackFishAssets;
        private string _activePoolLabel = "GLOBAL";
        private bool _uiCreated = false;

        public override void OnInitializeMelon()
        {
            base.OnInitializeMelon();

            try
            {
                // Load settings from disk, then keep old/bad values from a
                // prior mod version from preventing the overlay from starting.
                LoadSettings();
                if (uint.TryParse(_settings.Seed, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out uint savedSeed) && savedSeed != 0)
                    _cardSeed = savedSeed;
                _settings.Size = Mathf.Clamp(_settings.Size, 3, 7);
                if (float.IsNaN(_settings.CardScale) || float.IsInfinity(_settings.CardScale))
                    _settings.CardScale = 1.0f;
                _settings.CardScale = Mathf.Clamp(_settings.CardScale, 0.75f, 3.00f);

                // Read the player's own local fish names and texture paths.
                // The fallback keeps the overlay usable if a game update moves
                // or temporarily removes those assets.
                _languages = GameLocalization.Discover(Application.streamingAssetsPath);
                _settings.Language = ResolveLanguage(_settings.Language);
                _interfaceStrings = GameLocalization.LoadInterface(Application.streamingAssetsPath, _settings.Language);
                _fishAssets = LoadFishAssets();
                _mapCatalog = LoadMapCatalog();

                // Generate the card from the selected scope and current seed.
                _card = GenerateCardForCurrentSettings();

                // Create UI instances (lazy — CreateRoot NOT called yet)
                _ui = new BingoUI();
                _ui.SetCard(_card);
                _ui.SetMysteryImageDirectory(Path.Combine(Application.streamingAssetsPath, "Textures", "Fish"));
                _ui.SetPoolLabel(_activePoolLabel);
                _ui.SetSeed(_cardSeed);
                _ui.SetCellClickHandler(OnCellClicked);
                _ui.SetClearMarksHandler(OnClearMarksClicked);
                _ui.SetNewCardHandler(OnNewCardClicked);
                _ui.SetScaleChangedHandler(OnCardScaleChanged);
                _ui.SetSettings(_settings.PreferLatin, _settings.HideImages, _settings.HiddenFishImages, _settings.CardScale);

                _settingsUI = new SettingsUI(this, _settings);
                _ui.SetSettingsClickHandler(() =>
                {
                    if (_settingsUI != null) _settingsUI.ToggleVisible();
                });
                _uiCreated = true;

                MelonLogger.Msg("[FH Bingo] Mod initialized. Press F1 to toggle bingo card.");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[FH Bingo] Failed to initialize: " + ex.Message);
                MelonLogger.Error("[FH Bingo] Stack trace: " + ex.StackTrace);
            }
        }

        public override void OnUpdate()
        {
            base.OnUpdate();

            if (!_uiCreated || _ui == null) return;

            // Ensure EventSystem exists (scene changes destroy it)
            EnsureEventSystem();

            // Toggle key (defaults to F1). When the settings dialog is open,
            // F1 closes that dialog instead of passing a click through to the card.
            if (Input.GetKeyDown(_settings.ToggleKey))
            {
                if (_settingsUI != null && _settingsUI.IsVisible)
                {
                    _settingsUI.SetVisible(false);
                    return;
                }

                string keyName = Enum.GetName(typeof(KeyCode), _settings.ToggleKey) ?? _settings.ToggleKey.ToString();
                MelonLogger.Msg("[FH Bingo] " + keyName + " pressed — toggling card.");
                _ui.ToggleVisible();
                MelonLogger.Msg("[FH Bingo] Card " + (_ui.IsVisible ? "shown" : "hidden"));
                return;
            }

            // The settings popup consumes its own clicks but leaves the card
            // interactive elsewhere, including the draggable header.
            if (_settingsUI != null && _settingsUI.IsVisible)
            {
                _settingsUI.UpdatePosition(_ui.GetWidgetBounds());
                if (_settingsUI.CheckClicks()) return;
            }

            _ui.CheckClicks();
        }

        /// <summary>
        /// Create an EventSystem if one doesn't exist (scene changes destroy it).
        /// </summary>
        private void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() != null) return;

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            UnityEngine.Object.DontDestroyOnLoad(esGo);
            MelonLogger.Msg("[FH Bingo] Created EventSystem.");
        }

        /// <summary>
        /// Called when a cell is clicked. Toggles its mark and reports a newly
        /// completed line; the overlay derives its visual highlights itself.
        /// </summary>
        private void OnCellClicked(int index)
        {
            if (_card == null || _ui == null) return;

            int completedBefore = CardGenerator.GetCompletedLines(_card).Count;
            _card = CardGenerator.ToggleCell(_card, index);
            _ui.UpdateCard(_card);

            int completedAfter = CardGenerator.GetCompletedLines(_card).Count;
            if (completedAfter > completedBefore)
                MelonLogger.Msg("[FH Bingo] BINGO! " + completedAfter + " line(s) completed!");
        }

        /// <summary>
        /// Clears player marks while retaining the free centre square and the
        /// same card layout.
        /// </summary>
        private void OnClearMarksClicked()
        {
            if (_card == null || _ui == null) return;

            _card = CardGenerator.ClearMarks(_card);
            _ui.UpdateCard(_card);
            MelonLogger.Msg("[FH Bingo] Cleared marked squares.");
        }

        /// <summary>
        /// Make a fresh card from the currently resolved pool. Existing marks
        /// belong to the old card and are intentionally not carried over.
        /// </summary>
        private void OnNewCardClicked()
        {
            if (_card == null || _ui == null) return;
            uint nextSeed;
            do { nextSeed = (uint)_seedRandom.Next(1, int.MaxValue); }
            while (nextSeed == _cardSeed);
            SetCardSeed(nextSeed);
            _card = GenerateCardForCurrentSettings();
            SaveSettings();
            _ui.UpdateCard(_card);
            _ui.SetPoolLabel(_activePoolLabel);
            if (_settingsUI != null) _settingsUI.NotifyCardSeed(_cardSeed);
            MelonLogger.Msg("[FH Bingo] New card generated from " + _activePoolLabel + ". Previous marks cleared.");
        }

        private void OnCardScaleChanged(float scale)
        {
            _settings.CardScale = scale;
            SaveSettings();
            if (_settingsUI != null) _settingsUI.NotifyCardScale(scale);
        }

        public uint CardSeed => _cardSeed;

        // The settings UI validates the value before calling this method.
        public void SetCardSeed(uint seed)
        {
            _cardSeed = seed;
            _settings.Seed = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_ui != null) _ui.SetSeed(seed);
        }

        /// <summary>
        /// Exposes the maps that could be matched from the player's local
        /// FisherHUB cache. SettingsUI only reads this list.
        /// </summary>
        public IList<MapCatalogEntry> GetAvailableMaps()
        {
            return _mapCatalog != null ? _mapCatalog.Maps : new List<MapCatalogEntry>();
        }

        public bool HasMapCatalog => _mapCatalog != null && _mapCatalog.Maps.Count > 0;
        public IList<GameLanguage> GetAvailableLanguages() => _languages;

        public string InterfaceText(string key, string fallback)
        {
            return _interfaceStrings.TryGetValue(key, out string value) ? value : fallback;
        }

        private string ResolveLanguage(string requested)
        {
            foreach (var language in _languages)
                if (string.Equals(language.Folder, requested, StringComparison.OrdinalIgnoreCase)) return language.Folder;
            foreach (var language in _languages)
                if (string.Equals(language.Folder, "English", StringComparison.OrdinalIgnoreCase)) return language.Folder;
            return _languages.Count > 0 ? _languages[0].Folder : string.Empty;
        }

        public void ReloadLanguage()
        {
            string previousMap = _mapCatalog?.FindMap(_settings.MapId)?.Name;
            _settings.Language = ResolveLanguage(_settings.Language);
            _interfaceStrings = GameLocalization.LoadInterface(Application.streamingAssetsPath, _settings.Language);
            _fishAssets = LoadFishAssets();
            _mapCatalog = LoadMapCatalog();

            // Keep the same objectives and marks; only replace names by game ID.
            var byId = new Dictionary<int, FishAsset>();
            foreach (var fish in _fishAssets) byId[fish.GameId] = fish;
            if (_card != null && !_usingFallbackFishAssets)
                foreach (var cell in _card.Cells)
                    if (!cell.IsFree && cell.GameId.HasValue && byId.TryGetValue(cell.GameId.Value, out FishAsset fish))
                    {
                        cell.Name = fish.Name;
                        cell.LatinName = fish.LatinName;
                    }
            string currentMap = _mapCatalog?.FindMap(_settings.MapId)?.Name;
            if (!string.IsNullOrEmpty(previousMap) && !string.IsNullOrEmpty(currentMap))
                _activePoolLabel = _activePoolLabel.Replace(previousMap, currentMap);
            if (_ui != null)
            {
                _ui.UpdateCard(_card);
                _ui.SetPoolLabel(_activePoolLabel);
            }
        }

        /// <summary>
        /// Applies visual settings without losing progress. A grid-size or pool
        /// change requires a fresh card because its available fish change.
        /// </summary>
        public void ApplySettings(bool regenerateCard)
        {
            if (_card == null || _ui == null) return;

            _ui.SetSettings(_settings.PreferLatin, _settings.HideImages, _settings.HiddenFishImages, _settings.CardScale);
            if (!regenerateCard) return;

            _card = GenerateCardForCurrentSettings();
            _ui.UpdateCard(_card);
            _ui.SetPoolLabel(_activePoolLabel);
            MelonLogger.Msg("[FH Bingo] New " + _settings.Size + "×" + _settings.Size + " card generated from " + _activePoolLabel + ".");
        }

        /// <summary>
        /// Compatibility entry point for callers that explicitly request a new
        /// card with the current settings.
        /// </summary>
        public void RebuildCard()
        {
            ApplySettings(true);
        }

        /// <summary>
        /// Save settings to disk.
        /// </summary>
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
                    ["Size"] = _settings.Size,
                    ["PreferLatin"] = _settings.PreferLatin,
                    ["Language"] = _settings.Language,
                    ["HideImages"] = _settings.HideImages,
                    ["SizeRequirements"] = _settings.SizeRequirements,
                    ["HiddenFishImages"] = _settings.HiddenFishImages,
                    ["CardScale"] = _settings.CardScale,
                    ["Seed"] = _settings.Seed,
                    ["ToggleKey"] = _settings.ToggleKey.ToString(),
                    ["DraftsFolderPath"] = _settings.DraftsFolderPath,
                };

                var json = MiniJson.Encode(dto);
                File.WriteAllText(path, json);
                MelonLogger.Msg("[FH Bingo] Settings saved.");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[FH Bingo] Failed to save settings: " + ex.Message);
            }
        }

        /// <summary>
        /// Load settings from disk.
        /// </summary>
        private void LoadSettings()
        {
            var path = Path.Combine(GetModSettingsDirectory(), SettingsFileName);
            if (!File.Exists(path)) return;

            try
            {
                var json = File.ReadAllText(path);
                var obj = MiniJson.Decode(json) as Dictionary<string, object>;
                if (obj == null) return;

                _settings = new ModSettings
                {
                    ScopeKind = (CardScope)Enum.Parse(typeof(CardScope), GetStr(obj, "ScopeKind", "Global"), true),
                    MapId = GetInt(obj, "MapId", 1),
                    Size = GetInt(obj, "Size", 5),
                    PreferLatin = GetBool(obj, "PreferLatin", false),
                    Language = GetStr(obj, "Language", "English"),
                    HideImages = GetBool(obj, "HideImages", false),
                    SizeRequirements = GetBool(obj, "SizeRequirements", false),
                    HiddenFishImages = GetBool(obj, "HiddenFishImages", false),
                    CardScale = GetFloat(obj, "CardScale", 1.0f),
                    Seed = GetStr(obj, "Seed", string.Empty),
                    ToggleKey = (KeyCode)Enum.Parse(typeof(KeyCode), GetStr(obj, "ToggleKey", "F1"), true),
                    DraftsFolderPath = GetStr(obj, "DraftsFolderPath", string.Empty),
                };
            }
            catch (Exception ex)
            {
                MelonLogger.Error("[FH Bingo] Failed to load settings: " + ex.Message);
            }
        }

        private static string GetModSettingsDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FisherHUB", "Mod");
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

        /// <summary>
        /// Uses the running game's StreamingAssets folder rather than bundling
        /// any names or art with this mod. A small fallback list protects the
        /// card from a missing or changed local game installation.
        /// </summary>
        private List<FishAsset> LoadFishAssets()
        {
            var assets = GameFishAssets.LoadFromStreamingAssets(Application.streamingAssetsPath, _settings.Language, out string status);
            if (assets.Count > 0) WriteFishAssetReport(assets);

            if (assets.Count >= GameFishAssets.MinimumFishForLargestCard)
            {
                _usingFallbackFishAssets = false;
                MelonLogger.Msg("[FH Bingo] " + status);
                return assets;
            }

            _usingFallbackFishAssets = true;
            MelonLogger.Msg("[FH Bingo] " + status + " Using fallback fish names.");
            return GameFishAssets.CreateFallback(50);
        }

        private MapCatalog LoadMapCatalog()
        {
            var catalog = LocalMapCatalog.LoadLatest(out string status);
            MelonLogger.Msg("[FH Bingo] " + status);
            if (catalog == null) return null;

            var mapNames = GameFishAssets.LoadMapNamesFromStreamingAssets(
                Application.streamingAssetsPath,
                _settings.Language,
                out string mapNameStatus);
            int appliedNames = catalog.ApplyLocalizedNames(mapNames);
            MelonLogger.Msg("[FH Bingo] " + mapNameStatus + " Applied " + appliedNames + " local map names to the catalog.");
            return catalog;
        }

        private BingoCard GenerateCardForCurrentSettings()
        {
            var pool = ResolveFishPool();
            bool useSizes = _settings.SizeRequirements;
            if (useSizes)
            {
                int needed = RequiredFishForCard(_settings.Size);
                var eligible = FishWithExistingSizeImages(pool);
                int eligibleCount = CountObjectives(eligible, true);
                if (eligibleCount < needed && !ReferenceEquals(pool, _fishAssets))
                {
                    var globalEligible = FishWithExistingSizeImages(_fishAssets);
                    if (CountObjectives(globalEligible, true) >= needed)
                    {
                        _activePoolLabel = "GLOBAL FALLBACK · SIZE IMAGES " + eligibleCount + "/" + needed;
                        MelonLogger.Msg("[FH Bingo] The selected map has only " + eligibleCount +
                            " unique fish-size objectives with local art; using the global size-qualified pool.");
                        eligible = globalEligible;
                        eligibleCount = CountObjectives(eligible, true);
                    }
                }
                if (eligibleCount >= needed)
                {
                    pool = eligible;
                    _activePoolLabel += " · SIZES";
                }
                else
                {
                    // Do not invent objectives without images or leave the card unusable.
                    useSizes = false;
                    _activePoolLabel += " · SIZES OFF " + eligibleCount + "/" + needed;
                    MelonLogger.Msg("[FH Bingo] Not enough local size images for this card (" + eligibleCount +
                        "/" + needed + "). Generating normal objectives instead.");
                }
            }
            MelonLogger.Msg("[FH Bingo] Card pool: " + _activePoolLabel + ".");
            return CardGenerator.GenerateCard(_settings.Size, pool, _cardSeed, useSizes);
        }

        private static List<FishAsset> FishWithExistingSizeImages(List<FishAsset> fish)
        {
            var result = new List<FishAsset>();
            foreach (var asset in fish)
            {
                var available = new List<FishSizeVariant>();
                foreach (var variant in asset.SizeVariants)
                    if (File.Exists(variant.TexturePath)) available.Add(variant);
                if (available.Count > 0)
                    result.Add(new FishAsset(asset.GameId, asset.Name, asset.LatinName, asset.TexturePath, available));
            }
            return result;
        }

        private List<FishAsset> ResolveFishPool()
        {
            if (_usingFallbackFishAssets)
            {
                _activePoolLabel = "GLOBAL FALLBACK";
                return _fishAssets;
            }

            if (_settings.ScopeKind != CardScope.Map)
            {
                _activePoolLabel = "GLOBAL · " + _fishAssets.Count + " fish";
                return _fishAssets;
            }

            if (_mapCatalog == null)
            {
                _activePoolLabel = "GLOBAL FALLBACK · MAP CATALOG UNAVAILABLE";
                MelonLogger.Msg("[FH Bingo] Map mode was selected, but no usable local catalog is available. Using the global pool.");
                return _fishAssets;
            }

            var map = _mapCatalog.FindMap(_settings.MapId);
            if (map == null)
            {
                _activePoolLabel = "GLOBAL FALLBACK · MAP NOT FOUND";
                MelonLogger.Msg("[FH Bingo] Saved map id " + _settings.MapId + " was not found in the local catalog. Using the global pool.");
                return _fishAssets;
            }

            var mapPool = GetMapFishPool(map);
            int objectiveCount = CountObjectives(mapPool, _settings.SizeRequirements);

            int needed = RequiredFishForCard(_settings.Size);
            if (objectiveCount < needed)
            {
                _activePoolLabel = "GLOBAL FALLBACK · " + map.Name + " " + objectiveCount + "/" + needed;
                MelonLogger.Msg("[FH Bingo] Map \"" + map.Name + "\" resolved " + objectiveCount + " local objectives, but " + needed +
                    " are required for a " + _settings.Size + "×" + _settings.Size + " card. Using the global pool.");
                return _fishAssets;
            }

            _activePoolLabel = "MAP · " + map.Name + " · " + mapPool.Count + " fish";
            MelonLogger.Msg("[FH Bingo] Map \"" + map.Name + "\" resolved " + mapPool.Count + " local fish for this card.");
            return mapPool;
        }

        private List<FishAsset> GetMapFishPool(MapCatalogEntry map)
        {
            var assetsByGameId = new Dictionary<int, FishAsset>();
            foreach (var asset in _fishAssets)
                if (!assetsByGameId.ContainsKey(asset.GameId)) assetsByGameId.Add(asset.GameId, asset);
            var result = new List<FishAsset>();
            var seen = new HashSet<int>();
            foreach (int id in map.GameFishIds)
                if (seen.Add(id) && assetsByGameId.TryGetValue(id, out FishAsset asset)) result.Add(asset);
            return result;
        }

        // Counts exactly the objectives that can be generated with local data.
        public int GetMapObjectiveCount(int mapId, bool requireSize)
        {
            var map = _mapCatalog?.FindMap(mapId);
            return map == null || _usingFallbackFishAssets ? 0 : CountObjectives(GetMapFishPool(map), requireSize);
        }

        private static int CountObjectives(List<FishAsset> fish, bool requireSize)
        {
            var seen = new HashSet<string>();
            foreach (var asset in fish)
            {
                if (!requireSize) seen.Add(asset.GameId.ToString());
                else foreach (var variant in asset.SizeVariants)
                    if (File.Exists(variant.TexturePath)) seen.Add(asset.GameId + ":" + variant.Index);
            }
            return seen.Count;
        }

        private static int RequiredFishForCard(int size)
        {
            int total = size * size;
            return size % 2 == 1 ? total - 1 : total;
        }

        private static void WriteFishAssetReport(List<FishAsset> assets)
        {
            try
            {
                string reportPath = GameFishAssets.WriteAssetReport(
                    GetModSettingsDirectory(),
                    Application.streamingAssetsPath,
                    assets);
                MelonLogger.Msg("[FH Bingo] Fish asset audit written to: " + reportPath);
            }
            catch (Exception ex)
            {
                // An audit is diagnostic only; it must never stop the bingo
                // card from using local fish data.
                MelonLogger.Error("[FH Bingo] Could not write fish asset audit: " + ex.Message);
            }
        }
    }
}

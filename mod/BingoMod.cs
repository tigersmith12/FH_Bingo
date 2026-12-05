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
    /// Minimal FH Bingo mod for Fisher Online (MelonLoader / Il2Cpp / net6).
    /// Shows a text-only 5x5 bingo card when F1 is pressed.
    /// </summary>
    public class BingoMod : MelonMod
    {
        private const string SettingsFileName = "fh_bingo_mod_settings.json";

        private BingoUI _ui;
        private SettingsUI _settingsUI;
        private BingoCard _card;
        private ModSettings _settings = new ModSettings();
        private bool _uiCreated = false;

        public override void OnInitializeMelon()
        {
            base.OnInitializeMelon();

            try
            {
                // Load settings from disk
                LoadSettings();

                // Build hardcoded fish names (no external data needed)
                var names = BuildFishNames();

                // Generate the card (deterministic seed)
                _card = CardGenerator.GenerateCard(_settings.Size, names, 12345);

                // Create UI instances (lazy — CreateRoot NOT called yet)
                _ui = new BingoUI();
                _ui.SetCard(_card);
                _ui.SetCellClickHandler(OnCellClicked);
                _ui.SetSettings(_settings.PreferLatin, _settings.HideImages, _settings.CardScale);

                _settingsUI = new SettingsUI(this, _settings);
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

            // Toggle key (defaults to F1)
            if (Input.GetKeyDown(_settings.ToggleKey))
            {
                // Don't toggle card if settings is open
                if (_settingsUI != null && _settingsUI.IsVisible) return;

                string keyName = Enum.GetName(typeof(KeyCode), _settings.ToggleKey) ?? _settings.ToggleKey.ToString();
                MelonLogger.Msg("[FH Bingo] " + keyName + " pressed — toggling card.");
                _ui.ToggleVisible();
                MelonLogger.Msg("[FH Bingo] Card " + (_ui.IsVisible ? "shown" : "hidden"));
            }

            // Poll UI clicks
            if (_settingsUI != null) _settingsUI.CheckClicks();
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
        /// Called when a cell is clicked. Toggles the mark and checks for wins.
        /// </summary>
        private void OnCellClicked(int index)
        {
            if (_card == null || _ui == null) return;

            MelonLogger.Msg("[FH Bingo] Cell clicked: " + index);

            _card = CardGenerator.ToggleCell(_card, index);
            _ui.UpdateCard(_card);

            var lines = CardGenerator.GetCompletedLines(_card);
            if (lines.Count > 0)
            {
                MelonLogger.Msg("[FH Bingo] BINGO! " + lines.Count + " line(s) completed!");
                _ui.HighlightLines(lines);
            }
        }

        /// <summary>
        /// Regenerate card with current settings (called from SettingsUI Save).
        /// </summary>
        public void RebuildCard()
        {
            if (_card == null || _ui == null) return;

            // Apply settings to UI
            _ui.SetSettings(_settings.PreferLatin, _settings.HideImages, _settings.CardScale);

            var names = BuildFishNames();
            _card = CardGenerator.GenerateCard(_settings.Size, names, 12345);
            _ui.UpdateCard(_card);
            MelonLogger.Msg("[FH Bingo] New card generated: " + _settings.Size + "×" + _settings.Size);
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
                    ["HideImages"] = _settings.HideImages,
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
                    HideImages = GetBool(obj, "HideImages", false),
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
        /// Hardcoded list of 24 example fish names.
        /// Works with zero external data files.
        /// </summary>
        private static List<string> BuildFishNames()
        {
            var names = new List<string>();
            for (int i = 1; i <= 50; i++)
                names.Add("Fish " + i);
            return names;
        }
    }
}

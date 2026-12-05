using System;
using System.Collections.Generic;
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
        private BingoUI _ui;
        private BingoCard _card;
        private bool _uiCreated = false;

        public override void OnInitializeMelon()
        {
            base.OnInitializeMelon();

            try
            {
                // Build hardcoded fish names (no external data needed)
                var names = BuildFishNames();

                // Generate the card (deterministic seed)
                _card = CardGenerator.GenerateCard(5, names, 12345);

                // Create UI instance (lazy — CreateRoot is NOT called yet)
                _ui = new BingoUI();
                _ui.SetCard(_card);
                _ui.SetCellClickHandler(OnCellClicked);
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

            // Ensure EventSystem exists (scene changes can destroy it)
            EnsureEventSystem();

            // Toggle key — F1 by default
            if (Input.GetKeyDown(KeyCode.F1))
            {
                MelonLogger.Msg("[FH Bingo] F1 pressed — toggling card.");
                _ui.ToggleVisible();
                MelonLogger.Msg("[FH Bingo] Card " + (_ui.IsVisible ? "shown" : "hidden"));
            }

            // Poll UI clicks (SettingsUI buttons/cog, BingoUI cells)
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
        /// Hardcoded list of 24 example fish names.
        /// Works with zero external data files.
        /// </summary>
        private static List<string> BuildFishNames()
        {
            var names = new List<string>();
            for (int i = 1; i <= 24; i++)
                names.Add("Fish " + i);
            return names;
        }
    }
}

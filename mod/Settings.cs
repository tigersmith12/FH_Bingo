using System;
using System.Collections.Generic;
using UnityEngine;

namespace FH_BingoMod;

/// <summary>
/// Card scope: which fish pool to draw from when generating a card.
/// </summary>
public enum CardScope
{
    Global,   // All maps (Global)
    Map,      // Single map
    MultiMap, // Multiple maps (checkboxes)
}

/// <summary>
/// Runtime settings. Default drafts path resolves dynamically to the current
/// user's %LOCALAPPDATA%\FisherHUB\Mod\drafts instead of being hardcoded.
/// Can be overridden by editing fh_bingo_mod_settings.json.
/// </summary>
public class ModSettings
{
    public static string DefaultDraftsPath =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FisherHUB", "Mod", "drafts");

    public ModSettings()
    {
        DraftsFolderPath = DefaultDraftsPath;
    }

    public CardScope ScopeKind { get; set; } = CardScope.Global;
    public int MapId { get; set; } = 1;
    public List<int> SelectedMapIds { get; set; } = new();
    public int Size { get; set; } = 5;
    public bool IncludeSizes { get; set; }
    public bool PreferLatin { get; set; }
    public bool HideImages { get; set; }
    public string Seed { get; set; } = string.Empty;
    public KeyCode ToggleKey { get; set; } = KeyCode.F1;
    public string DraftsFolderPath { get; set; } = string.Empty;
    public bool AutoMarkEnabled { get; set; } = true;
}

/// <summary>
/// DTO for persisting settings to fh_bingo_mod_settings.json.
/// </summary>
public class ModSettingsDto
{
    public string ScopeKind { get; set; } = "Global";
    public int MapId { get; set; } = 1;
    public List<int> SelectedMapIds { get; set; } = new();
    public int Size { get; set; } = 5;
    public bool IncludeSizes { get; set; }
    public bool PreferLatin { get; set; }
    public bool HideImages { get; set; }
    public string Seed { get; set; } = string.Empty;
    public string ToggleKey { get; set; } = "F1";
    public string DraftsFolderPath { get; set; } = string.Empty;
    public bool AutoMarkEnabled { get; set; } = true;
}

/// <summary>
/// DTO for persisting settings to fh_bingo_mod_settings.json.
/// </summary>
public class ModSettingsDto
{
    public string ScopeKind { get; set; } = "Global";
    public int MapId { get; set; } = 1;
    public List<int> SelectedMapIds { get; set; } = new();
    public int Size { get; set; } = 5;
    public bool IncludeSizes { get; set; }
    public bool PreferLatin { get; set; }
    public string Seed { get; set; } = string.Empty;
    public string ToggleKey { get; set; } = "F1";
    public string DraftsFolderPath { get; set; } = string.Empty;
    public bool AutoMarkEnabled { get; set; } = true;
}

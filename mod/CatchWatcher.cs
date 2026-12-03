using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FH_BingoMod;

/// <summary>
/// Parses FisherHUB Mod draft JSON files (C:\Users\<user>\AppData\Local\FisherHUB\Mod\drafts\<uuid>.json).
/// Each draft records a single caught fish.
/// </summary>
public class DraftCatch
{
    /// <summary>In-game fish id (matches catalog Species.gameId).</summary>
    [JsonPropertyName("gameId")]
    public int GameId { get; set; }

    /// <summary>Resolved catalog species id.</summary>
    [JsonPropertyName("catalogId")]
    public int CatalogId { get; set; } = -1;

    /// <summary>In-game map id, if present.</summary>
    [JsonPropertyName("mapId")]
    public int? MapId { get; set; }

    /// <summary>Weight in grams.</summary>
    [JsonPropertyName("weightGrams")]
    public double? WeightGrams { get; set; }

    /// <summary>Length in cm.</summary>
    [JsonPropertyName("lengthCm")]
    public double? LengthCm { get; set; }

    /// <summary>ISO timestamp of the catch.</summary>
    [JsonPropertyName("caughtAtUtc")]
    public string CaughtAtUtc { get; set; } = string.Empty;
}

/// <summary>
/// Reads and parses all .json draft files from a folder.
/// Returns resolved catches (catalogId filled) plus unresolved game ids.
/// </summary>
public static class CatchWatcher
{
    /// <summary>
    /// Parse a single draft JSON string into a DraftCatch (catalogId unresolved).
    /// Returns null if the file is not a valid draft.
    /// </summary>
    public static DraftCatch? ParseDraftText(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;

            if (!root.TryGetProperty("snapshot", out var snapshot))
                return null;

            var fields = snapshot.GetProperty("fields");

            // fishGameId.normalized.id → game id
            var fishGameId = fields.GetProperty("fishGameId").GetProperty("normalized");
            var gameIdRaw = fishGameId.GetProperty("id");
            if (gameIdRaw.ValueKind != JsonValueKind.Number) return null;
            var gameId = gameIdRaw.GetInt32();

            // mapGameId.normalized.id → map id (optional)
            int? mapId = null;
            if (fields.TryGetProperty("mapGameId", out var mapGameId))
            {
                var normalized = mapGameId.GetProperty("normalized");
                if (normalized.TryGetProperty("id", out var mapIdRaw) && mapIdRaw.ValueKind == JsonValueKind.Number)
                    mapId = mapIdRaw.GetInt32();
            }

            // weight / length (optional)
            double? weight = null;
            if (fields.TryGetProperty("weightGrams", out var w) &&
                w.TryGetProperty("normalized", out var wNorm) &&
                wNorm.ValueKind == JsonValueKind.Number)
                weight = wNorm.GetDouble();

            double? length = null;
            if (fields.TryGetProperty("lengthCm", out var l) &&
                l.TryGetProperty("normalized", out var lNorm) &&
                lNorm.ValueKind == JsonValueKind.Number)
                length = lNorm.GetDouble();

            // caughtAtUtc
            string caughtAt = string.Empty;
            if (root.TryGetProperty("caughtAtUtc", out var cat))
                caughtAt = cat.GetString() ?? string.Empty;

            return new DraftCatch
            {
                GameId = gameId,
                CatalogId = -1,
                MapId = mapId,
                WeightGrams = weight,
                LengthCm = length,
                CaughtAtUtc = caughtAt,
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Read all .json files from a folder and parse them into draft catches.
    /// Non-JSON files and unreadable files are skipped.
    /// </summary>
    public static List<DraftCatch> ReadDraftsFromFolder(string folderPath)
    {
        var catches = new List<DraftCatch>();

        if (!Directory.Exists(folderPath))
            return catches;

        foreach (var file in Directory.GetFiles(folderPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var text = File.ReadAllText(file);
                var c = ParseDraftText(text);
                if (c != null) catches.Add(c);
            }
            catch
            {
                // skip unreadable files
            }
        }

        return catches;
    }

    /// <summary>
    /// Resolve raw draft catches against the catalog: map each gameId to its catalog species id.
    /// Deduplicates by gameId.
    /// </summary>
    public static (List<DraftCatch> Resolved, List<int> Unresolved) ResolveCatches(
        List<DraftCatch> rawCatches, Dictionary<int, int> gameIdToCatalogId)
    {
        var resolved = new List<DraftCatch>();
        var unresolved = new List<int>();
        var seen = new HashSet<int>();

        foreach (var c in rawCatches)
        {
            if (seen.Contains(c.GameId)) continue;
            seen.Add(c.GameId);

            if (gameIdToCatalogId.TryGetValue(c.GameId, out var catalogId))
            {
                resolved.Add(new DraftCatch
                {
                    GameId = c.GameId,
                    CatalogId = catalogId,
                    MapId = c.MapId,
                    WeightGrams = c.WeightGrams,
                    LengthCm = c.LengthCm,
                    CaughtAtUtc = c.CaughtAtUtc,
                });
            }
            else
            {
                unresolved.Add(c.GameId);
            }
        }

        return (resolved, unresolved);
    }
}

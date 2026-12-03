using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace FH_BingoMod;

/// <summary>
/// Parses FisherHUB Mod draft JSON files (C:\Users\<user>\AppData\Local\FisherHUB\Mod\drafts\<uuid>.json).
/// Each draft records a single caught fish.
/// </summary>
public class DraftCatch
{
    /// <summary>In-game fish id (matches catalog Species.gameId).</summary>
    public int GameId { get; set; }

    /// <summary>Resolved catalog species id.</summary>
    public int CatalogId { get; set; } = -1;

    /// <summary>In-game map id, if present.</summary>
    public int MapId { get; set; } = -1;

    /// <summary>Weight in grams.</summary>
    public double WeightGrams { get; set; } = -1;

    /// <summary>Length in cm.</summary>
    public double LengthCm { get; set; } = -1;

    /// <summary>ISO timestamp of the catch.</summary>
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
    /// Returns default if the file is not a valid draft.
    /// </summary>
    public static DraftCatch ParseDraftText(string text)
    {
        try
        {
            var serializer = new JavaScriptSerializer();
            var obj = serializer.Deserialize<object>(text) as Dictionary<string, object>;
            if (obj == null) return default;

            if (!obj.TryGetValue("snapshot", out var snapshotObj)) return default;
            var snapshot = snapshotObj as Dictionary<string, object>;
            if (snapshot == null) return default;

            if (!snapshot.TryGetValue("fields", out var fieldsObj)) return default;
            var fields = fieldsObj as Dictionary<string, object>;
            if (fields == null) return default;

            // fishGameId.normalized.id → game id
            if (!fields.TryGetValue("fishGameId", out var fishGameIdObj)) return default;
            var fishGameId = fishGameIdObj as Dictionary<string, object>;
            if (fishGameId == null) return default;
            if (!fishGameId.TryGetValue("normalized", out var normalizedObj)) return default;
            var normalized = normalizedObj as Dictionary<string, object>;
            if (normalized == null) return default;
            if (!normalized.TryGetValue("id", out var gameIdRaw)) return default;
            var gameId = Convert.ToInt32(gameIdRaw);

            // mapGameId.normalized.id → map id (optional)
            int mapId = -1;
            if (fields.TryGetValue("mapGameId", out var mapGameIdObj))
            {
                var mapGameId = mapGameIdObj as Dictionary<string, object>;
                if (mapGameId != null && mapGameId.TryGetValue("normalized", out var mapNormObj))
                {
                    var mapNorm = mapNormObj as Dictionary<string, object>;
                    if (mapNorm != null && mapNorm.TryGetValue("id", out var mapIdRaw))
                        mapId = Convert.ToInt32(mapIdRaw);
                }
            }

            // weight / length from snapshot.diagnostics.fish (optional)
            double weight = -1;
            double length = -1;
            if (snapshot.TryGetValue("diagnostics", out var diagObj))
            {
                var diag = diagObj as Dictionary<string, object>;
                if (diag != null && diag.TryGetValue("fish", out var fishObj))
                {
                    var fish = fishObj as Dictionary<string, object>;
                    if (fish != null)
                    {
                        if (fish.TryGetValue("weight", out var wRaw))
                            weight = Convert.ToDouble(wRaw);
                        if (fish.TryGetValue("length", out var lRaw))
                            length = Convert.ToDouble(lRaw);
                    }
                }
            }

            // caughtAtUtc at root level
            string caughtAt = string.Empty;
            if (obj.TryGetValue("caughtAtUtc", out var caughtAtObj))
                caughtAt = Convert.ToString(caughtAtObj);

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
            return default;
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
                if (c.GameId != 0) catches.Add(c);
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FH_Bingo
{
    /// <summary>
    /// One map from the player's locally cached FisherHUB catalog. SiteMapId is
    /// the catalog's stable map id; GameFishIds are Fisher Online's local fish
    /// ids, which are the ids used by fishLang.txt and Textures/Fish.
    /// </summary>
    public sealed class MapCatalogEntry
    {
        public int SiteMapId { get; }
        public int GameMapId { get; }
        public string Name { get; private set; }
        public List<int> GameFishIds { get; }
        public int CatalogFishCount { get; }

        public MapCatalogEntry(int siteMapId, int gameMapId, string name, List<int> gameFishIds, int catalogFishCount)
        {
            SiteMapId = siteMapId;
            GameMapId = gameMapId;
            Name = string.IsNullOrWhiteSpace(name) ? "Map #" + siteMapId : name.Trim();
            GameFishIds = gameFishIds ?? new List<int>();
            CatalogFishCount = catalogFishCount;
        }

        public void SetLocalizedName(string name)
        {
            if (!string.IsNullOrWhiteSpace(name)) Name = name.Trim();
        }
    }

    /// <summary>
    /// A validated local map catalog. It contains metadata and ids only; it
    /// never reads, copies, or uploads FisherHUB or game artwork.
    /// </summary>
    public sealed class MapCatalog
    {
        public string SourcePath { get; }
        public List<MapCatalogEntry> Maps { get; }
        public int FishMappingCount { get; }

        public MapCatalog(string sourcePath, List<MapCatalogEntry> maps, int fishMappingCount)
        {
            SourcePath = sourcePath ?? string.Empty;
            Maps = maps ?? new List<MapCatalogEntry>();
            FishMappingCount = fishMappingCount;
        }

        public MapCatalogEntry FindMap(int siteMapId)
        {
            foreach (var map in Maps)
            {
                if (map.SiteMapId == siteMapId) return map;
            }
            return null;
        }

        /// <summary>
        /// Uses names from the player's selected game language whenever the
        /// catalog map has a mapped game id.
        /// </summary>
        public int ApplyLocalizedNames(Dictionary<int, string> namesByGameMapId)
        {
            if (namesByGameMapId == null || namesByGameMapId.Count == 0) return 0;

            int changed = 0;
            foreach (var map in Maps)
            {
                if (map.GameMapId > 0 && namesByGameMapId.TryGetValue(map.GameMapId, out string name))
                {
                    map.SetLocalizedName(name);
                    changed++;
                }
            }

            Maps.Sort((left, right) =>
            {
                int byName = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
                return byName != 0 ? byName : left.SiteMapId.CompareTo(right.SiteMapId);
            });
            return changed;
        }
    }

    /// <summary>
    /// Reads the cache created locally by the FisherHUB mod/launcher. The cache
    /// is optional: callers keep the global bingo pool when it is unavailable
    /// or incompatible with a future catalog schema.
    /// </summary>
    public static class LocalMapCatalog
    {
        private const long MaxCatalogBytes = 64L * 1024L * 1024L;
        private const int MaxRowsToRead = 10000;

        public static MapCatalog LoadLatest(out string status)
        {
            string cacheDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FisherHUB", "Mod", "catalog-cache");

            if (!Directory.Exists(cacheDirectory))
            {
                status = "No local FisherHUB catalog cache was found. Map mode will stay unavailable.";
                return null;
            }

            var candidates = new List<string>();
            try
            {
                foreach (var path in Directory.GetFiles(cacheDirectory, "*.json"))
                    candidates.Add(path);
            }
            catch (Exception ex)
            {
                status = "Could not inspect the local FisherHUB catalog cache: " + ex.Message;
                return null;
            }

            if (candidates.Count == 0)
            {
                status = "The local FisherHUB catalog cache contains no JSON files. Map mode will stay unavailable.";
                return null;
            }

            candidates.Sort((left, right) =>
            {
                int byDate = GetLastWriteTicks(right).CompareTo(GetLastWriteTicks(left));
                return byDate != 0 ? byDate : StringComparer.OrdinalIgnoreCase.Compare(left, right);
            });

            var errors = new List<string>();
            foreach (var path in candidates)
            {
                var catalog = LoadFromFile(path, out string fileStatus);
                if (catalog != null)
                {
                    status = fileStatus;
                    return catalog;
                }
                if (errors.Count < 2) errors.Add(Path.GetFileName(path) + ": " + fileStatus);
            }

            status = "No usable local FisherHUB map catalog was found.";
            if (errors.Count > 0) status += " " + string.Join(" | ", errors);
            return null;
        }

        /// <summary>
        /// Parses either the live cache ({ document: { ... } }) or the derived
        /// catalog shape used by the companion browser project. Supporting both
        /// shapes makes the reader resilient while still trusting only local
        /// files.
        /// </summary>
        public static MapCatalog LoadFromFile(string catalogPath, out string status)
        {
            status = string.Empty;
            if (string.IsNullOrWhiteSpace(catalogPath) || !File.Exists(catalogPath))
            {
                status = "Catalog file was not found.";
                return null;
            }

            try
            {
                var info = new FileInfo(catalogPath);
                if (info.Length <= 0 || info.Length > MaxCatalogBytes)
                {
                    status = "Catalog file size is outside the supported range.";
                    return null;
                }

                string json = File.ReadAllText(catalogPath, new UTF8Encoding(false, false));
                var root = MiniJson.Decode(json) as Dictionary<string, object>;
                if (root == null)
                {
                    status = "Catalog JSON root was not an object.";
                    return null;
                }

                Dictionary<string, object> document = root;
                if (root.TryGetValue("document", out object wrapped) && wrapped is Dictionary<string, object> wrappedDocument)
                    document = wrappedDocument;

                if (!TryGetArray(document, "maps", out var rawMaps) || rawMaps.Count == 0)
                {
                    status = "Catalog contains no maps array.";
                    return null;
                }

                var gameFishIdBySiteId = new Dictionary<int, int>();
                var gameMapIdBySiteId = new Dictionary<int, int>();
                ReadDirectFishMappings(document, gameFishIdBySiteId);
                ReadMappings(document, gameFishIdBySiteId, gameMapIdBySiteId);

                var maps = new List<MapCatalogEntry>();
                var seenSiteMapIds = new HashSet<int>();
                int skippedMaps = 0;
                for (int i = 0; i < rawMaps.Count && i < MaxRowsToRead; i++)
                {
                    if (!(rawMaps[i] is Dictionary<string, object> rawMap))
                    {
                        skippedMaps++;
                        continue;
                    }
                    if (!TryGetPositiveInt(rawMap, "id", out int siteMapId))
                    {
                        skippedMaps++;
                        continue;
                    }
                    if (!TryGetArray(rawMap, "fishIds", out var rawFishIds))
                    {
                        skippedMaps++;
                        continue;
                    }
                    if (!seenSiteMapIds.Add(siteMapId))
                    {
                        skippedMaps++;
                        continue;
                    }

                    var gameFishIds = new List<int>();
                    var seenGameFishIds = new HashSet<int>();
                    int catalogFishCount = 0;
                    for (int fishIndex = 0; fishIndex < rawFishIds.Count && fishIndex < MaxRowsToRead; fishIndex++)
                    {
                        if (!TryPositiveInt(rawFishIds[fishIndex], out int siteFishId)) continue;
                        catalogFishCount++;
                        if (gameFishIdBySiteId.TryGetValue(siteFishId, out int gameFishId) && seenGameFishIds.Add(gameFishId))
                            gameFishIds.Add(gameFishId);
                    }

                    // A map without any known game fish cannot make a usable
                    // bingo pool, so leave it out of the selector.
                    if (gameFishIds.Count == 0)
                    {
                        skippedMaps++;
                        continue;
                    }

                    int gameMapId = 0;
                    if (!TryGetPositiveInt(rawMap, "gameId", out gameMapId))
                        gameMapIdBySiteId.TryGetValue(siteMapId, out gameMapId);

                    string name = GetFirstString(rawMap, "name", "title", "displayName", "gameName");
                    maps.Add(new MapCatalogEntry(siteMapId, gameMapId, name, gameFishIds, catalogFishCount));
                }

                maps.Sort((left, right) =>
                {
                    int byName = StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
                    return byName != 0 ? byName : left.SiteMapId.CompareTo(right.SiteMapId);
                });

                if (maps.Count == 0)
                {
                    status = "Catalog had " + rawMaps.Count + " maps but none could be matched to local game fish ids.";
                    return null;
                }

                status = "Loaded local FisherHUB map catalog: " + maps.Count + " usable maps and " +
                    gameFishIdBySiteId.Count + " fish id mappings from " + Path.GetFileName(catalogPath) + ".";
                if (skippedMaps > 0) status += " Skipped " + skippedMaps + " unmapped map entries.";
                return new MapCatalog(catalogPath, maps, gameFishIdBySiteId.Count);
            }
            catch (Exception ex)
            {
                status = "Could not parse local map catalog: " + ex.Message;
                return null;
            }
        }

        private static void ReadDirectFishMappings(
            Dictionary<string, object> document,
            Dictionary<int, int> gameFishIdBySiteId)
        {
            if (!TryGetArray(document, "fish", out var rawFish)) return;

            for (int i = 0; i < rawFish.Count && i < MaxRowsToRead; i++)
            {
                if (!(rawFish[i] is Dictionary<string, object> fish)) continue;
                if (!TryGetPositiveInt(fish, "id", out int siteFishId)) continue;
                if (!TryGetPositiveInt(fish, "gameId", out int gameFishId)) continue;
                SetSmallestMapping(gameFishIdBySiteId, siteFishId, gameFishId);
            }
        }

        private static void ReadMappings(
            Dictionary<string, object> document,
            Dictionary<int, int> gameFishIdBySiteId,
            Dictionary<int, int> gameMapIdBySiteId)
        {
            if (!TryGetArray(document, "mappings", out var rawMappings)) return;

            for (int i = 0; i < rawMappings.Count && i < MaxRowsToRead; i++)
            {
                if (!(rawMappings[i] is Dictionary<string, object> mapping)) continue;
                string nameSpace = GetFirstString(mapping, "namespace");
                if (!TryGetPositiveInt(mapping, "siteId", out int siteId)) continue;
                if (!TryGetPositiveInt(mapping, "gameId", out int gameId)) continue;

                if (string.Equals(nameSpace, "fish", StringComparison.OrdinalIgnoreCase))
                    SetSmallestMapping(gameFishIdBySiteId, siteId, gameId);
                else if (string.Equals(nameSpace, "map", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(nameSpace, "maps", StringComparison.OrdinalIgnoreCase))
                    SetSmallestMapping(gameMapIdBySiteId, siteId, gameId);
            }
        }

        private static void SetSmallestMapping(Dictionary<int, int> mappings, int siteId, int gameId)
        {
            if (!mappings.TryGetValue(siteId, out int existing) || gameId < existing)
                mappings[siteId] = gameId;
        }

        private static bool TryGetArray(Dictionary<string, object> source, string key, out List<object> array)
        {
            array = null;
            return source != null && source.TryGetValue(key, out object value) && (array = value as List<object>) != null;
        }

        private static bool TryGetPositiveInt(Dictionary<string, object> source, string key, out int value)
        {
            value = 0;
            return source != null && source.TryGetValue(key, out object raw) && TryPositiveInt(raw, out value);
        }

        private static bool TryPositiveInt(object raw, out int value)
        {
            value = 0;
            if (raw is int integer)
            {
                value = integer;
                return value > 0;
            }
            if (raw is long longValue && longValue > 0 && longValue <= int.MaxValue)
            {
                value = (int)longValue;
                return true;
            }
            if (raw is double doubleValue && doubleValue > 0 && doubleValue <= int.MaxValue && Math.Floor(doubleValue) == doubleValue)
            {
                value = (int)doubleValue;
                return true;
            }
            if (raw is string text)
                return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;
            return false;
        }

        private static string GetFirstString(Dictionary<string, object> source, params string[] keys)
        {
            if (source == null) return string.Empty;
            foreach (var key in keys)
            {
                if (source.TryGetValue(key, out object value) && value is string text && !string.IsNullOrWhiteSpace(text))
                    return text.Trim();
            }
            return string.Empty;
        }

        private static long GetLastWriteTicks(string path)
        {
            try
            {
                return File.GetLastWriteTimeUtc(path).Ticks;
            }
            catch
            {
                return 0L;
            }
        }
    }
}

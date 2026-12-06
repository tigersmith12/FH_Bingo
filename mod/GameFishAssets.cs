using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FH_Bingo
{
    /// <summary>A real local size-specific texture for one fish.</summary>
    public sealed class FishSizeVariant
    {
        private static readonly string[] Names = { "Tiny", "Small", "Medium", "Large", "Trophy" };
        public int Index { get; }
        public string TexturePath { get; }
        public string Name => Names[Index];

        public FishSizeVariant(int index, string texturePath)
        {
            if (index < 0 || index >= Names.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Index = index;
            TexturePath = texturePath ?? string.Empty;
        }
    }

    /// <summary>
    /// One fish as represented by the player's own installed game files.
    /// GameId is shared by fishLang.txt and Textures/Fish/&lt;id&gt;.png.
    /// </summary>
    public sealed class FishAsset
    {
        public int GameId { get; }
        public string Name { get; }
        public string LatinName { get; }
        public string TexturePath { get; }
        public List<FishSizeVariant> SizeVariants { get; }

        public FishAsset(int gameId, string name, string latinName, string texturePath, List<FishSizeVariant> sizeVariants = null)
        {
            GameId = gameId;
            Name = name ?? string.Empty;
            LatinName = latinName ?? string.Empty;
            TexturePath = texturePath ?? string.Empty;
            SizeVariants = sizeVariants ?? new List<FishSizeVariant>();
        }
    }

    /// <summary>
    /// Reads local Fisher Online data only. Nothing from StreamingAssets is
    /// copied, uploaded, or committed: the mod holds file paths and loads the
    /// few textures that are visible on the current card at runtime.
    /// </summary>
    public static class GameFishAssets
    {
        public const int MinimumFishForLargestCard = 48;

        /// <summary>
        /// Loads fish names from Localization/&lt;language&gt;/fishLang.txt and pairs
        /// them with the game's own Textures/Fish/&lt;gameId&gt;.png when it exists.
        /// An empty requestedLanguage prefers English, then any valid language.
        /// </summary>
        public static List<FishAsset> LoadFromStreamingAssets(
            string streamingAssetsPath,
            string requestedLanguage,
            out string status)
        {
            status = string.Empty;
            if (string.IsNullOrWhiteSpace(streamingAssetsPath) || !Directory.Exists(streamingAssetsPath))
            {
                status = "StreamingAssets folder was not available.";
                return new List<FishAsset>();
            }

            try
            {
                var localizationRoot = Path.Combine(streamingAssetsPath, "Localization");
                var languageDirectory = FindLanguageDirectory(localizationRoot, requestedLanguage);
                if (string.IsNullOrEmpty(languageDirectory))
                {
                    status = "No Localization language folder with fishLang.txt was found.";
                    return new List<FishAsset>();
                }

                var fishLanguagePath = Path.Combine(languageDirectory, "fishLang.txt");
                var names = ParseFishLanguage(File.ReadAllText(fishLanguagePath, new UTF8Encoding(false, false)));
                if (names.Count == 0)
                {
                    status = "fishLang.txt contained no usable [FISHES] name entries.";
                    return new List<FishAsset>();
                }

                var fishTextureDirectory = Path.Combine(streamingAssetsPath, "Textures", "Fish");
                var assets = new List<FishAsset>();
                var missingPreview = new List<string>();
                int baseThumbnailCount = 0;
                int missingThumbnailCount = 0;
                foreach (var pair in names)
                {
                    // Base art is only <id>.png. Numbered files are used
                    // exclusively for explicit size objectives.
                    string texturePath = Path.Combine(fishTextureDirectory, pair.Key + ".png");
                    if (File.Exists(texturePath))
                    {
                        baseThumbnailCount++;
                    }
                    else
                    {
                        texturePath = string.Empty;
                        missingThumbnailCount++;
                        if (missingPreview.Count < 8)
                            missingPreview.Add(pair.Value.Name + " (" + pair.Key + ")");
                    }

                    var variants = new List<FishSizeVariant>();
                    for (int sizeIndex = 0; sizeIndex <= 4; sizeIndex++)
                    {
                        string variantPath = Path.Combine(fishTextureDirectory, pair.Key + "_" + sizeIndex + ".png");
                        if (File.Exists(variantPath)) variants.Add(new FishSizeVariant(sizeIndex, variantPath));
                    }
                    assets.Add(new FishAsset(pair.Key, pair.Value.Name, pair.Value.LatinName, texturePath, variants));
                }
                assets.Sort((left, right) => left.GameId.CompareTo(right.GameId));

                status = "Loaded " + assets.Count + " fish names from " + Path.GetFileName(languageDirectory) +
                    "; base thumbnails: " + baseThumbnailCount + " found, " + missingThumbnailCount + " unavailable.";
                if (missingPreview.Count > 0)
                    status += " First missing: " + string.Join(", ", missingPreview) + ".";
                return assets;
            }
            catch (Exception ex)
            {
                status = "Could not read local game fish data: " + ex.Message;
                return new List<FishAsset>();
            }
        }

        /// <summary>
        /// Parses the verified game's INI-style [FISHES] keys:
        /// &lt;positive id&gt;_Name and &lt;positive id&gt;_Latn. The last non-empty
        /// value wins, matching the game's localization-file behavior.
        /// </summary>
        public static Dictionary<int, FishNamePair> ParseFishLanguage(string text)
        {
            var commonNames = new Dictionary<int, string>();
            var latinNames = new Dictionary<int, string>();
            bool inFishSection = false;

            if (string.IsNullOrEmpty(text)) return new Dictionary<int, FishNamePair>();

            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("//") || line.StartsWith(";") || line.StartsWith("#"))
                    continue;

                if (line.StartsWith("[") && line.EndsWith("]") && line.Length >= 3)
                {
                    var section = line.Substring(1, line.Length - 2).Trim();
                    inFishSection = string.Equals(section, "FISHES", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inFishSection) continue;

                int equalsIndex = line.IndexOf('=');
                if (equalsIndex <= 0) continue;

                string key = line.Substring(0, equalsIndex).Trim();
                string value = line.Substring(equalsIndex + 1).Trim();
                if (value.Length == 0) continue;

                int underscoreIndex = key.IndexOf('_');
                if (underscoreIndex <= 0 || underscoreIndex >= key.Length - 1) continue;

                if (!int.TryParse(key.Substring(0, underscoreIndex), NumberStyles.Integer, CultureInfo.InvariantCulture, out int gameId) || gameId <= 0)
                    continue;

                string suffix = key.Substring(underscoreIndex + 1);
                if (string.Equals(suffix, "Name", StringComparison.OrdinalIgnoreCase))
                    commonNames[gameId] = value;
                else if (string.Equals(suffix, "Latn", StringComparison.OrdinalIgnoreCase))
                    latinNames[gameId] = value;
            }

            var result = new Dictionary<int, FishNamePair>();
            foreach (var pair in commonNames)
            {
                latinNames.TryGetValue(pair.Key, out string latinName);
                result[pair.Key] = new FishNamePair(pair.Value, latinName ?? string.Empty);
            }
            return result;
        }

        /// <summary>
        /// Reads local map names from Localization/&lt;language&gt;/maps.txt. Map
        /// names are optional for bingo generation, but make the manual map
        /// selector understandable in the player's game language.
        /// </summary>
        public static Dictionary<int, string> LoadMapNamesFromStreamingAssets(
            string streamingAssetsPath,
            string requestedLanguage,
            out string status)
        {
            status = string.Empty;
            if (string.IsNullOrWhiteSpace(streamingAssetsPath) || !Directory.Exists(streamingAssetsPath))
            {
                status = "StreamingAssets folder was not available for map names.";
                return new Dictionary<int, string>();
            }

            try
            {
                string localizationRoot = Path.Combine(streamingAssetsPath, "Localization");
                string languageDirectory = FindLanguageDirectory(localizationRoot, requestedLanguage);
                if (string.IsNullOrEmpty(languageDirectory))
                {
                    status = "No Localization language folder with fishLang.txt was found for map names.";
                    return new Dictionary<int, string>();
                }

                string mapsPath = Path.Combine(languageDirectory, "maps.txt");
                if (!File.Exists(mapsPath))
                {
                    status = "No maps.txt was found in " + Path.GetFileName(languageDirectory) + ".";
                    return new Dictionary<int, string>();
                }

                var names = ParseMapLanguage(File.ReadAllText(mapsPath, new UTF8Encoding(false, false)));
                status = "Loaded " + names.Count + " map names from " + Path.GetFileName(languageDirectory) + ".";
                return names;
            }
            catch (Exception ex)
            {
                status = "Could not read local game map names: " + ex.Message;
                return new Dictionary<int, string>();
            }
        }

        /// <summary>
        /// Parses `[MAP_NAMES]` entries in maps.txt: `<positive id>_Name`.
        /// As with the fish localization parser, the last non-empty value wins.
        /// </summary>
        public static Dictionary<int, string> ParseMapLanguage(string text)
        {
            var result = new Dictionary<int, string>();
            bool inMapNamesSection = false;
            if (string.IsNullOrEmpty(text)) return result;

            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("//") || line.StartsWith(";") || line.StartsWith("#"))
                    continue;

                if (line.StartsWith("[") && line.EndsWith("]") && line.Length >= 3)
                {
                    string section = line.Substring(1, line.Length - 2).Trim();
                    inMapNamesSection = string.Equals(section, "MAP_NAMES", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inMapNamesSection) continue;

                int equalsIndex = line.IndexOf('=');
                if (equalsIndex <= 0) continue;

                string key = line.Substring(0, equalsIndex).Trim();
                string value = line.Substring(equalsIndex + 1).Trim();
                if (value.Length == 0) continue;

                int underscoreIndex = key.IndexOf('_');
                if (underscoreIndex <= 0 || underscoreIndex >= key.Length - 1) continue;
                if (!int.TryParse(key.Substring(0, underscoreIndex), NumberStyles.Integer, CultureInfo.InvariantCulture, out int gameMapId) || gameMapId <= 0)
                    continue;

                string suffix = key.Substring(underscoreIndex + 1);
                if (string.Equals(suffix, "Name", StringComparison.OrdinalIgnoreCase))
                    result[gameMapId] = value;
            }
            return result;
        }

        /// <summary>
        /// Writes a text-only audit of the local names and base-image files.
        /// It records paths and metadata only; no Fisher Online images are
        /// copied out of StreamingAssets.
        /// </summary>
        public static string WriteAssetReport(
            string reportDirectory,
            string streamingAssetsPath,
            List<FishAsset> assets)
        {
            if (string.IsNullOrWhiteSpace(reportDirectory))
                throw new ArgumentException("A report directory is required.", nameof(reportDirectory));
            if (assets == null)
                throw new ArgumentNullException(nameof(assets));

            Directory.CreateDirectory(reportDirectory);
            string reportPath = Path.Combine(reportDirectory, "fh_bingo_fish_asset_report.txt");
            string fishTextureDirectory = Path.Combine(streamingAssetsPath ?? string.Empty, "Textures", "Fish");
            var records = new StringBuilder();
            int foundCount = 0;
            int missingCount = 0;

            foreach (var asset in assets)
            {
                string expectedPath = Path.Combine(fishTextureDirectory, asset.GameId + ".png");
                bool found = !string.IsNullOrWhiteSpace(asset.TexturePath) && File.Exists(asset.TexturePath);
                string status = found ? "FOUND" : "MISSING";
                string fileSize = string.Empty;

                if (found)
                {
                    foundCount++;
                    try
                    {
                        fileSize = new FileInfo(asset.TexturePath).Length.ToString(CultureInfo.InvariantCulture);
                    }
                    catch
                    {
                        fileSize = "unknown";
                    }
                }
                else
                {
                    missingCount++;
                }

                records.Append(status).Append(" | ")
                    .Append(asset.GameId).Append(" | ")
                    .Append(ReportField(asset.Name)).Append(" | ")
                    .Append(ReportField(asset.LatinName)).Append(" | ")
                    .Append(expectedPath).Append(" | ")
                    .Append(fileSize).AppendLine();
            }

            var report = new StringBuilder();
            report.AppendLine("FH Bingo local fish asset report");
            report.AppendLine("Generated (UTC): " + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            report.AppendLine("This is a text-only diagnostic report. It does not copy game images.");
            report.AppendLine("StreamingAssets: " + (streamingAssetsPath ?? string.Empty));
            report.AppendLine("Expected base art: Textures\\Fish\\<game id>.png");
            report.AppendLine("Named fish records: " + assets.Count + "; base images found: " + foundCount + "; unavailable: " + missingCount + ".");
            report.AppendLine();
            report.AppendLine("STATUS | GAME ID | COMMON NAME | LATIN NAME | EXPECTED BASE IMAGE | BYTES");
            report.Append(records);

            File.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(false));
            return reportPath;
        }

        /// <summary>
        /// Keeps the mod usable if the local game files are unavailable.
        /// </summary>
        public static List<FishAsset> CreateFallback(int count)
        {
            var assets = new List<FishAsset>();
            for (int i = 1; i <= count; i++)
                assets.Add(new FishAsset(i, "Fish " + i, string.Empty, string.Empty));
            return assets;
        }

        private static string ReportField(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Replace("|", "/");
        }

        private static string FindLanguageDirectory(string localizationRoot, string requestedLanguage)
        {
            if (!Directory.Exists(localizationRoot)) return string.Empty;

            var candidates = new List<string>();
            foreach (var directory in Directory.GetDirectories(localizationRoot))
            {
                if (File.Exists(Path.Combine(directory, "fishLang.txt"))) candidates.Add(directory);
            }
            if (candidates.Count == 0) return string.Empty;

            if (!string.IsNullOrWhiteSpace(requestedLanguage))
            {
                foreach (var candidate in candidates)
                {
                    if (string.Equals(Path.GetFileName(candidate), requestedLanguage.Trim(), StringComparison.OrdinalIgnoreCase))
                        return candidate;
                }
            }

            foreach (var candidate in candidates)
            {
                if (string.Equals(Path.GetFileName(candidate), "English", StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }

            candidates.Sort(StringComparer.OrdinalIgnoreCase);
            return candidates[0];
        }
    }

    /// <summary>
    /// The two name forms available in fishLang.txt for a game fish id.
    /// </summary>
    public sealed class FishNamePair
    {
        public string Name { get; }
        public string LatinName { get; }

        public FishNamePair(string name, string latinName)
        {
            Name = name ?? string.Empty;
            LatinName = latinName ?? string.Empty;
        }
    }
}

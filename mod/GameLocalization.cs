using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;

namespace FH_Bingo
{
    /// <summary>Metadata and paths into the player's installed game, never copied into the mod.</summary>
    public sealed class GameLanguage
    {
        public string Folder { get; }
        public string DisplayName { get; }
        public string IconPath { get; }

        public GameLanguage(string folder, string displayName, string iconPath)
        {
            Folder = folder;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? folder : displayName;
            IconPath = iconPath ?? string.Empty;
        }
    }

    public static class GameLocalization
    {
        public static List<GameLanguage> Discover(string streamingAssetsPath)
        {
            var result = new List<GameLanguage>();
            if (string.IsNullOrWhiteSpace(streamingAssetsPath)) return result;
            string root = Path.Combine(streamingAssetsPath, "Localization");
            if (!Directory.Exists(root)) return result;
            try
            {
                foreach (string directory in Directory.GetDirectories(root))
                {
                    if (!File.Exists(Path.Combine(directory, "fishLang.txt"))) continue;
                    string folder = Path.GetFileName(directory);
                    string display = ReadDisplayName(Path.Combine(directory, "_LANGINFO.xml"));
                    string icon = Path.Combine(directory, "imageIcon.jpg");
                    result.Add(new GameLanguage(folder, display, File.Exists(icon) ? icon : string.Empty));
                }
                result.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Folder, b.Folder));
            }
            catch (Exception) { /* Missing or unreadable local metadata should not stop the card. */ }
            return result;
        }

        private static string ReadDisplayName(string path)
        {
            if (!File.Exists(path)) return string.Empty;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var reader = XmlReader.Create(path, settings))
                    while (reader.Read())
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == "lang")
                            return reader.GetAttribute("full") ?? string.Empty;
            }
            catch (Exception) { }
            return string.Empty;
        }

        /// <summary>Reads indexed keys only from the selected local [INTERFACE] section.</summary>
        public static Dictionary<string, string> LoadInterface(string streamingAssetsPath, string folder)
        {
            var empty = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(streamingAssetsPath) || string.IsNullOrWhiteSpace(folder)) return empty;
            // Only folders actually discovered below Localization are allowed.
            GameLanguage selected = null;
            foreach (var language in Discover(streamingAssetsPath))
                if (string.Equals(language.Folder, folder, StringComparison.OrdinalIgnoreCase)) { selected = language; break; }
            if (selected == null) return empty;
            string path = Path.Combine(streamingAssetsPath, "Localization", selected.Folder, "InterfaceLang.txt");
            try { return File.Exists(path) ? ParseInterface(File.ReadAllText(path, new UTF8Encoding(false, false))) : empty; }
            catch (Exception) { return empty; }
        }

        public static Dictionary<string, string> ParseInterface(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inInterface = false;
            if (string.IsNullOrEmpty(text)) return result;
            foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("//")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    inInterface = string.Equals(line.Substring(1, line.Length - 2).Trim(), "INTERFACE", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inInterface) continue;
                int index = line.IndexOf('=');
                if (index <= 0) continue;
                string key = line.Substring(0, index).Trim();
                string value = line.Substring(index + 1).Trim();
                if (key.Length > 0 && value.Length > 0) result[key] = value;
            }
            return result;
        }
    }
}

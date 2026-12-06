using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace FH_Bingo
{
    /// <summary>
    /// Card scope: which fish pool to draw from when generating a card.
    /// </summary>
    public enum CardScope
    {
        Global,   // All maps (Global)
        Map,      // Single map
    }

    /// <summary>
    /// Runtime settings. Values persist to fh_bingo_mod_settings.json.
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
        public int Size { get; set; } = 5;
        public bool PreferLatin { get; set; } = false;
        public string Language { get; set; } = "English";
        public bool HideImages { get; set; } = false;
        public bool SizeRequirements { get; set; } = false;
        public bool HiddenFishImages { get; set; } = false;
        public float CardScale { get; set; } = 1.0f;
        public string Seed { get; set; } = string.Empty;
        public KeyCode ToggleKey { get; set; } = KeyCode.F1;
        public string DraftsFolderPath { get; set; } = string.Empty;
    }

    /// <summary>
    /// Tiny hand-rolled JSON encoder/decoder. Settings use a flat dictionary,
    /// while the optional local map catalog also needs nested arrays/objects.
    /// Keeping this dependency-free avoids shipping another JSON library with
    /// the MelonLoader mod.
    /// </summary>
    public static class MiniJson
    {
        public static string Encode(Dictionary<string, object> dict)
        {
            var sb = new StringBuilder();
            sb.Append('{');
            bool first = true;
            foreach (var kv in dict)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(EncodeString(kv.Key));
                sb.Append(':');
                sb.Append(EncodeValue(kv.Value));
            }
            sb.Append('}');
            return sb.ToString();
        }

        public static object Decode(string json)
        {
            var reader = new JsonReader(json);
            return reader.ReadValue();
        }

        private static string EncodeString(string s)
        {
            var sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u" + ((int)c).ToString("X4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static string EncodeValue(object v)
        {
            if (v == null) return "null";
            if (v is string s) return EncodeString(s);
            if (v is bool b) return b ? "true" : "false";
            if (v is int i) return i.ToString(CultureInfo.InvariantCulture);
            if (v is long l) return l.ToString(CultureInfo.InvariantCulture);
            if (v is double d) return d.ToString(CultureInfo.InvariantCulture);
            if (v is float f) return f.ToString(CultureInfo.InvariantCulture);
            return EncodeString(v.ToString());
        }

        private class JsonReader
        {
            private readonly string _s;
            private int _i;

            public JsonReader(string s) { _s = s; }

            public object ReadValue()
            {
                SkipWhitespace();
                if (_i >= _s.Length) return null;
                char c = _s[_i];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't') return ReadTrue();
                if (c == 'f') return ReadFalse();
                if (c == 'n') { _i += 4; return null; }
                return ReadNumber();
            }

            private Dictionary<string, object> ReadObject()
            {
                var dict = new Dictionary<string, object>();
                _i++; // '{'
                SkipWhitespace();
                if (_i < _s.Length && _s[_i] == '}') { _i++; return dict; }
                while (true)
                {
                    SkipWhitespace();
                    string key = ReadString();
                    SkipWhitespace();
                    _i++; // ':'
                    object val = ReadValue();
                    dict[key] = val;
                    SkipWhitespace();
                    if (_i < _s.Length && _s[_i] == ',') { _i++; continue; }
                    if (_i < _s.Length && _s[_i] == '}') { _i++; break; }
                    break;
                }
                return dict;
            }

            private List<object> ReadArray()
            {
                var values = new List<object>();
                _i++; // '['
                SkipWhitespace();
                if (_i < _s.Length && _s[_i] == ']') { _i++; return values; }

                while (true)
                {
                    values.Add(ReadValue());
                    SkipWhitespace();
                    if (_i < _s.Length && _s[_i] == ',')
                    {
                        _i++;
                        continue;
                    }
                    if (_i < _s.Length && _s[_i] == ']')
                    {
                        _i++;
                        break;
                    }
                    throw new FormatException("Expected ',' or ']' in JSON array.");
                }
                return values;
            }

            private string ReadString()
            {
                _i++; // opening quote
                var sb = new StringBuilder();
                while (_i < _s.Length)
                {
                    char c = _s[_i++];
                    if (c == '"') break;
                    if (c == '\\' && _i < _s.Length)
                    {
                        char esc = _s[_i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'u':
                                if (_i + 4 <= _s.Length)
                                {
                                    sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber));
                                    _i += 4;
                                }
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }

            private bool ReadTrue() { _i += 4; return true; }
            private bool ReadFalse() { _i += 5; return false; }

            private double ReadNumber()
            {
                int start = _i;
                while (_i < _s.Length && "0123456789+-eE.".IndexOf(_s[_i]) >= 0) _i++;
                return double.Parse(_s.Substring(start, _i - start), CultureInfo.InvariantCulture);
            }

            private void SkipWhitespace()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FH_BingoMod
{
    /// <summary>
    /// Minimal JSON parser/serializer to avoid the System.Web.Extensions dependency.
    /// Handles objects, arrays, strings, numbers, booleans, and null.
    /// Decode returns Dictionary<string, object> / List<object> / string / int / double / bool / null.
    /// </summary>
    public static class MiniJson
    {
        public static object Decode(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var idx = 0;
            return ParseValue(json, ref idx);
        }

        public static string Encode(object obj)
        {
            var sb = new StringBuilder();
            SerializeValue(sb, obj);
            return sb.ToString();
        }

        private static object ParseValue(string json, ref int idx)
        {
            SkipWhitespace(json, ref idx);
            if (idx >= json.Length) return null;

            char c = json[idx];
            if (c == '{') return ParseObject(json, ref idx);
            if (c == '[') return ParseArray(json, ref idx);
            if (c == '"') return ParseString(json, ref idx);
            if (c == '-' || char.IsDigit(c)) return ParseNumber(json, ref idx);
            if (c == 't') return ParseLiteral(json, ref idx, "true", true);
            if (c == 'f') return ParseLiteral(json, ref idx, "false", false);
            if (c == 'n') return ParseLiteral(json, ref idx, "null", null);
            return null;
        }

        private static Dictionary<string, object> ParseObject(string json, ref int idx)
        {
            var dict = new Dictionary<string, object>();
            idx++; // skip {
            SkipWhitespace(json, ref idx);
            if (idx < json.Length && json[idx] == '}') { idx++; return dict; }

            while (true)
            {
                SkipWhitespace(json, ref idx);
                if (idx >= json.Length || json[idx] != '"') break;
                string key = ParseString(json, ref idx);
                SkipWhitespace(json, ref idx);
                if (idx >= json.Length || json[idx] != ':') break;
                idx++; // skip :
                object value = ParseValue(json, ref idx);
                dict[key] = value;
                SkipWhitespace(json, ref idx);
                if (idx >= json.Length) break;
                if (json[idx] == ',') { idx++; continue; }
                if (json[idx] == '}') { idx++; break; }
                break;
            }
            return dict;
        }

        private static List<object> ParseArray(string json, ref int idx)
        {
            var list = new List<object>();
            idx++; // skip [
            SkipWhitespace(json, ref idx);
            if (idx < json.Length && json[idx] == ']') { idx++; return list; }

            while (true)
            {
                object value = ParseValue(json, ref idx);
                list.Add(value);
                SkipWhitespace(json, ref idx);
                if (idx >= json.Length) break;
                if (json[idx] == ',') { idx++; continue; }
                if (json[idx] == ']') { idx++; break; }
                break;
            }
            return list;
        }

        private static string ParseString(string json, ref int idx)
        {
            idx++; // skip opening "
            var sb = new StringBuilder();
            while (idx < json.Length)
            {
                char c = json[idx++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (idx >= json.Length) break;
                    char next = json[idx++];
                    switch (next)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            var hex = json.Substring(idx, 4);
                            idx += 4;
                            sb.Append((char)int.Parse(hex, NumberStyles.HexNumber));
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

        private static object ParseNumber(string json, ref int idx)
        {
            int start = idx;
            if (idx < json.Length && json[idx] == '-') idx++;
            while (idx < json.Length && (char.IsDigit(json[idx]) || json[idx] == '.')) idx++;
            string numStr = json.Substring(start, idx - start);
            if (numStr.IndexOf('.') >= 0)
                return double.Parse(numStr, CultureInfo.InvariantCulture);
            return int.Parse(numStr, CultureInfo.InvariantCulture);
        }

        private static object ParseLiteral(string json, ref int idx, string literal, object value)
        {
            if (idx + literal.Length <= json.Length && json.Substring(idx, literal.Length) == literal)
            {
                idx += literal.Length;
                return value;
            }
            return null;
        }

        private static void SkipWhitespace(string json, ref int idx)
        {
            while (idx < json.Length && char.IsWhiteSpace(json[idx])) idx++;
        }

        private static void SerializeValue(StringBuilder sb, object obj)
        {
            if (obj == null) { sb.Append("null"); return; }
            if (obj is string s) { sb.Append('"'); sb.Append(EscapeString(s)); sb.Append('"'); return; }
            if (obj is bool b) { sb.Append(b ? "true" : "false"); return; }
            if (obj is int || obj is long || obj is double || obj is float || obj is decimal)
            {
                sb.Append(Convert.ToString(obj, CultureInfo.InvariantCulture));
                return;
            }
            if (obj is IDictionary<string, object> dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (var kvp in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"'); sb.Append(EscapeString(kvp.Key)); sb.Append('"');
                    sb.Append(':');
                    SerializeValue(sb, kvp.Value);
                }
                sb.Append('}');
                return;
            }
            if (obj is System.Collections.IList list)
            {
                sb.Append('[');
                bool first = true;
                foreach (var item in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    SerializeValue(sb, item);
                }
                sb.Append(']');
                return;
            }
            sb.Append("null");
        }

        private static string EscapeString(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u" + ((int)c).ToString("X4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}

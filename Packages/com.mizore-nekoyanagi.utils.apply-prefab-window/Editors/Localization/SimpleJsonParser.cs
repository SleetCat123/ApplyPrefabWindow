using System;
using System.Collections.Generic;
using System.Text;

namespace MizoreNekoyanagi.PublishUtil.ApplyPrefab.Localization
{
    /// <summary>
    /// シンプルなJSONパーサー
    /// LocalizationManager専用の軽量実装
    /// </summary>
    public static class SimpleJsonParser
    {
        /// <summary>
        /// JSONテキストをパースして平坦な辞書に変換
        /// </summary>
        public static Dictionary<string, string> Parse(string json)
        {
            var result = new Dictionary<string, string>();
            var obj = ParseObject(json, 0, out _);
            FlattenObject(obj, "", result);
            return result;
        }

        private static Dictionary<string, object> ParseObject(string json, int startIndex, out int endIndex)
        {
            var obj = new Dictionary<string, object>();
            int i = json.IndexOf('{', startIndex) + 1;

            while (i < json.Length)
            {
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;

                if (i >= json.Length || json[i] == '}')
                {
                    endIndex = i + 1;
                    return obj;
                }

                if (json[i] != '"')
                {
                    throw new FormatException($"Expected '\"' at position {i}");
                }

                string key = ParseString(json, i, out i);

                while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ':')) i++;

                object value = ParseValue(json, i, out i);
                obj[key] = value;

                while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ',')) i++;
            }

            endIndex = i;
            return obj;
        }

        private static object ParseValue(string json, int startIndex, out int endIndex)
        {
            int i = startIndex;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;

            if (i >= json.Length)
            {
                throw new FormatException("Unexpected end of JSON");
            }

            char c = json[i];

            if (c == '"')
            {
                return ParseString(json, i, out endIndex);
            }
            else if (c == '{')
            {
                return ParseObject(json, i, out endIndex);
            }
            else if (c == '[')
            {
                return ParseArray(json, i, out endIndex);
            }
            else if (c == 't' || c == 'f')
            {
                return ParseBoolean(json, i, out endIndex);
            }
            else if (c == 'n')
            {
                return ParseNull(json, i, out endIndex);
            }
            else
            {
                return ParseNumber(json, i, out endIndex);
            }
        }

        private static string ParseString(string json, int startIndex, out int endIndex)
        {
            int i = startIndex + 1;
            var sb = new StringBuilder();

            while (i < json.Length)
            {
                char c = json[i];

                if (c == '"')
                {
                    endIndex = i + 1;
                    return sb.ToString();
                }
                else if (c == '\\')
                {
                    i++;
                    if (i >= json.Length) break;

                    char escaped = json[i];
                    switch (escaped)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        default: sb.Append(escaped); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }

                i++;
            }

            throw new FormatException("Unterminated string");
        }

        private static List<object> ParseArray(string json, int startIndex, out int endIndex)
        {
            var array = new List<object>();
            int i = startIndex + 1;

            while (i < json.Length)
            {
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;

                if (i >= json.Length || json[i] == ']')
                {
                    endIndex = i + 1;
                    return array;
                }

                object value = ParseValue(json, i, out i);
                array.Add(value);

                while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ',')) i++;
            }

            endIndex = i;
            return array;
        }

        private static bool ParseBoolean(string json, int startIndex, out int endIndex)
        {
            if (json.Substring(startIndex).StartsWith("true"))
            {
                endIndex = startIndex + 4;
                return true;
            }
            else if (json.Substring(startIndex).StartsWith("false"))
            {
                endIndex = startIndex + 5;
                return false;
            }

            throw new FormatException($"Invalid boolean at position {startIndex}");
        }

        private static object ParseNull(string json, int startIndex, out int endIndex)
        {
            if (json.Substring(startIndex).StartsWith("null"))
            {
                endIndex = startIndex + 4;
                return null;
            }

            throw new FormatException($"Invalid null at position {startIndex}");
        }

        private static double ParseNumber(string json, int startIndex, out int endIndex)
        {
            int i = startIndex;
            while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '.' || json[i] == '-' || json[i] == 'e' || json[i] == 'E' || json[i] == '+'))
            {
                i++;
            }

            string numberStr = json.Substring(startIndex, i - startIndex);
            endIndex = i;

            if (double.TryParse(numberStr, out double result))
            {
                return result;
            }

            throw new FormatException($"Invalid number: {numberStr}");
        }

        private static void FlattenObject(Dictionary<string, object> obj, string prefix, Dictionary<string, string> result)
        {
            foreach (var kvp in obj)
            {
                string key = string.IsNullOrEmpty(prefix) ? kvp.Key : $"{prefix}.{kvp.Key}";

                if (kvp.Value is string stringValue)
                {
                    result[key] = stringValue;
                }
                else if (kvp.Value is Dictionary<string, object> nestedObj)
                {
                    FlattenObject(nestedObj, key, result);
                }
            }
        }
    }
}

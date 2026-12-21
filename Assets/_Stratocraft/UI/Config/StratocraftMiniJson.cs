#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Stratocraft.UI.Config
{
    /// <summary>
    /// Saf C# (.NET 10 + Unity 6 IL2CPP/Mono) sifir-bagimlilik RFC 8259 JSON okuyucu ve yazici.
    /// Bozuk/kesik JSON dosyalarinda istisna firlatmadan guvenli TryParse* donusu saglar.
    /// </summary>
    public static class StratocraftMiniJson
    {
        public static bool TryParseObject(string? json, out Dictionary<string, object?> result)
        {
            result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            var parser = new Parser(json!);
            if (!parser.TryParseValue(out object? root) || root is not Dictionary<string, object?> dict)
            {
                return false;
            }

            parser.SkipWhitespace();
            if (!parser.IsAtEnd)
            {
                return false;
            }

            result = dict;
            return true;
        }

        public static string Serialize(object? value, bool indented = true)
        {
            var sb = new StringBuilder(1024);
            WriteValue(sb, value, indented, 0);
            return sb.ToString();
        }

        public static string GetString(Dictionary<string, object?> map, string key, string fallback)
        {
            if (map.TryGetValue(key, out object? raw) && raw is string s)
            {
                return s;
            }

            return fallback;
        }

        public static int GetInt(Dictionary<string, object?> map, string key, int fallback)
        {
            if (!map.TryGetValue(key, out object? raw) || raw == null)
            {
                return fallback;
            }

            if (raw is long l)
            {
                return l < int.MinValue ? int.MinValue : (l > int.MaxValue ? int.MaxValue : (int)l);
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                if (d < int.MinValue) return int.MinValue;
                if (d > int.MaxValue) return int.MaxValue;
                return (int)Math.Round(d);
            }

            if (raw is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                return parsed;
            }

            return fallback;
        }

        public static long GetLong(Dictionary<string, object?> map, string key, long fallback)
        {
            if (!map.TryGetValue(key, out object? raw) || raw == null)
            {
                return fallback;
            }

            if (raw is long l)
            {
                return l;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                return (long)Math.Round(d);
            }

            if (raw is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
            {
                return parsed;
            }

            return fallback;
        }

        public static float GetFloat(Dictionary<string, object?> map, string key, float fallback)
        {
            if (!map.TryGetValue(key, out object? raw) || raw == null)
            {
                return fallback;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                return (float)d;
            }

            if (raw is long l)
            {
                return l;
            }

            if (raw is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
                !float.IsNaN(parsed) && !float.IsInfinity(parsed))
            {
                return parsed;
            }

            return fallback;
        }

        public static bool GetBool(Dictionary<string, object?> map, string key, bool fallback)
        {
            if (!map.TryGetValue(key, out object? raw) || raw == null)
            {
                return fallback;
            }

            if (raw is bool b)
            {
                return b;
            }

            if (raw is long l)
            {
                return l != 0;
            }

            if (raw is string s && bool.TryParse(s, out bool parsed))
            {
                return parsed;
            }

            return fallback;
        }

        public static TEnum GetEnum<TEnum>(Dictionary<string, object?> map, string key, TEnum fallback)
            where TEnum : struct, Enum
        {
            if (!map.TryGetValue(key, out object? raw) || raw == null)
            {
                return fallback;
            }

            if (raw is string s && Enum.TryParse(s, ignoreCase: true, out TEnum parsedName))
            {
                return parsedName;
            }

            if (raw is long l)
            {
                object boxed = Enum.ToObject(typeof(TEnum), l);
                if (Enum.IsDefined(typeof(TEnum), boxed))
                {
                    return (TEnum)boxed;
                }
            }

            return fallback;
        }

        public static Dictionary<string, object?>? GetObject(Dictionary<string, object?> map, string key)
        {
            if (map.TryGetValue(key, out object? raw) && raw is Dictionary<string, object?> obj)
            {
                return obj;
            }

            return null;
        }

        public static List<object?>? GetArray(Dictionary<string, object?> map, string key)
        {
            if (map.TryGetValue(key, out object? raw) && raw is List<object?> list)
            {
                return list;
            }

            return null;
        }

        private static void WriteValue(StringBuilder sb, object? value, bool indented, int depth)
        {
            switch (value)
            {
                case null:
                    sb.Append("null");
                    break;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    break;
                case string s:
                    WriteEscapedString(sb, s);
                    break;
                case int i:
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                    break;
                case uint u:
                    sb.Append(u.ToString(CultureInfo.InvariantCulture));
                    break;
                case long l:
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    break;
                case ulong ul:
                    sb.Append(ul.ToString(CultureInfo.InvariantCulture));
                    break;
                case float f:
                    if (float.IsNaN(f) || float.IsInfinity(f))
                    {
                        sb.Append("0");
                    }
                    else
                    {
                        sb.Append(f.ToString("0.####", CultureInfo.InvariantCulture));
                    }
                    break;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d))
                    {
                        sb.Append("0");
                    }
                    else
                    {
                        sb.Append(d.ToString("0.######", CultureInfo.InvariantCulture));
                    }
                    break;
                case IDictionary<string, object?> dict:
                    WriteObject(sb, dict, indented, depth);
                    break;
                case IList<object?> list:
                    WriteArray(sb, list, indented, depth);
                    break;
                case IList<string> strList:
                    WriteStringArray(sb, strList, indented, depth);
                    break;
                default:
                    WriteEscapedString(sb, value.ToString() ?? string.Empty);
                    break;
            }
        }

        private static void WriteObject(StringBuilder sb, IDictionary<string, object?> dict, bool indented, int depth)
        {
            if (dict.Count == 0)
            {
                sb.Append("{}");
                return;
            }

            sb.Append('{');
            bool first = true;
            foreach (KeyValuePair<string, object?> kv in dict)
            {
                if (!first)
                {
                    sb.Append(',');
                }

                first = false;
                if (indented)
                {
                    sb.Append('\n');
                    AppendIndent(sb, depth + 1);
                }

                WriteEscapedString(sb, kv.Key);
                sb.Append(indented ? ": " : ":");
                WriteValue(sb, kv.Value, indented, depth + 1);
            }

            if (indented)
            {
                sb.Append('\n');
                AppendIndent(sb, depth);
            }

            sb.Append('}');
        }

        private static void WriteArray(StringBuilder sb, IList<object?> list, bool indented, int depth)
        {
            if (list.Count == 0)
            {
                sb.Append("[]");
                return;
            }

            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                if (indented)
                {
                    sb.Append('\n');
                    AppendIndent(sb, depth + 1);
                }

                WriteValue(sb, list[i], indented, depth + 1);
            }

            if (indented)
            {
                sb.Append('\n');
                AppendIndent(sb, depth);
            }

            sb.Append(']');
        }

        private static void WriteStringArray(StringBuilder sb, IList<string> list, bool indented, int depth)
        {
            if (list.Count == 0)
            {
                sb.Append("[]");
                return;
            }

            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                if (indented)
                {
                    sb.Append('\n');
                    AppendIndent(sb, depth + 1);
                }

                WriteEscapedString(sb, list[i] ?? string.Empty);
            }

            if (indented)
            {
                sb.Append('\n');
                AppendIndent(sb, depth);
            }

            sb.Append(']');
        }

        private static void AppendIndent(StringBuilder sb, int depth)
        {
            for (int i = 0; i < depth; i++)
            {
                sb.Append("  ");
            }
        }

        private static void WriteEscapedString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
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
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private struct Parser
        {
            private readonly string _src;
            private int _pos;

            public Parser(string src)
            {
                _src = src;
                _pos = 0;
            }

            public bool IsAtEnd => _pos >= _src.Length;

            public void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public bool TryParseValue(out object? value)
            {
                value = null;
                SkipWhitespace();
                if (_pos >= _src.Length)
                {
                    return false;
                }

                char c = _src[_pos];
                if (c == '{') return TryParseObjectInternal(out value);
                if (c == '[') return TryParseArrayInternal(out value);
                if (c == '"')
                {
                    if (!TryParseString(out string str)) return false;
                    value = str;
                    return true;
                }

                if (c == 't') return TryConsumeLiteral("true", true, out value);
                if (c == 'f') return TryConsumeLiteral("false", false, out value);
                if (c == 'n') return TryConsumeLiteral("null", null, out value);
                if (c == '-' || (c >= '0' && c <= '9')) return TryParseNumber(out value);

                return false;
            }

            private bool TryParseObjectInternal(out object? value)
            {
                value = null;
                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                _pos++; // '{'
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    value = dict;
                    return true;
                }

                while (_pos < _src.Length)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != '"')
                    {
                        return false;
                    }

                    if (!TryParseString(out string key))
                    {
                        return false;
                    }

                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != ':')
                    {
                        return false;
                    }

                    _pos++;
                    if (!TryParseValue(out object? val))
                    {
                        return false;
                    }

                    dict[key] = val;
                    SkipWhitespace();
                    if (_pos >= _src.Length)
                    {
                        return false;
                    }

                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        value = dict;
                        return true;
                    }

                    return false;
                }

                return false;
            }

            private bool TryParseArrayInternal(out object? value)
            {
                value = null;
                var list = new List<object?>();
                _pos++; // '['
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    value = list;
                    return true;
                }

                while (_pos < _src.Length)
                {
                    if (!TryParseValue(out object? item))
                    {
                        return false;
                    }

                    list.Add(item);
                    SkipWhitespace();
                    if (_pos >= _src.Length)
                    {
                        return false;
                    }

                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        value = list;
                        return true;
                    }

                    return false;
                }

                return false;
            }

            private bool TryParseString(out string result)
            {
                result = string.Empty;
                if (_pos >= _src.Length || _src[_pos] != '"')
                {
                    return false;
                }

                _pos++; // '"'
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"')
                    {
                        result = sb.ToString();
                        return true;
                    }

                    if (c == '\\')
                    {
                        if (_pos >= _src.Length)
                        {
                            return false;
                        }

                        char esc = _src[_pos++];
                        switch (esc)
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
                                if (_pos + 4 > _src.Length)
                                {
                                    return false;
                                }

                                string hex = _src.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codeUnit))
                                {
                                    return false;
                                }

                                sb.Append((char)codeUnit);
                                _pos += 4;
                                break;
                            default:
                                return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return false;
            }

            private bool TryConsumeLiteral(string literal, object? literalValue, out object? value)
            {
                value = null;
                if (_pos + literal.Length > _src.Length)
                {
                    return false;
                }

                for (int i = 0; i < literal.Length; i++)
                {
                    if (_src[_pos + i] != literal[i])
                    {
                        return false;
                    }
                }

                _pos += literal.Length;
                value = literalValue;
                return true;
            }

            private bool TryParseNumber(out object? value)
            {
                value = null;
                int start = _pos;
                bool isFloat = false;
                if (_pos < _src.Length && _src[_pos] == '-')
                {
                    _pos++;
                }

                int digitsStart = _pos;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                {
                    _pos++;
                }

                if (_pos == digitsStart)
                {
                    return false;
                }

                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    int fracStart = _pos;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }

                    if (_pos == fracStart)
                    {
                        return false;
                    }
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-'))
                    {
                        _pos++;
                    }

                    int expStart = _pos;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }

                    if (_pos == expStart)
                    {
                        return false;
                    }
                }

                string token = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                {
                    value = l;
                    return true;
                }

                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    value = d;
                    return true;
                }

                return false;
            }
        }
    }
}

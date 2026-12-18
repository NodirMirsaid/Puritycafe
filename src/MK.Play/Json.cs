using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MK.Core;

namespace MK.Play
{
    /// <summary>
    /// Minimal JSON writer (no reflection): objects and arrays with automatic commas. Numbers are written in the
    /// invariant culture; <see cref="Fx"/> values with a fixed number of decimals.
    /// </summary>
    internal sealed class JsonOut
    {
        private readonly StringBuilder _sb = new StringBuilder(4096);
        private readonly List<bool> _first = new List<bool>();
        private readonly List<bool> _isObj = new List<bool>();
        private bool _afterKey;

        public JsonOut Obj()
        {
            Sep();
            _sb.Append('{');
            _first.Add(true);
            _isObj.Add(true);
            return this;
        }

        /// <summary>Closes the innermost object or array.</summary>
        public JsonOut End()
        {
            bool obj = _isObj[_isObj.Count - 1];
            _isObj.RemoveAt(_isObj.Count - 1);
            _first.RemoveAt(_first.Count - 1);
            _sb.Append(obj ? '}' : ']');
            return this;
        }

        public JsonOut Arr()
        {
            Sep();
            _sb.Append('[');
            _first.Add(true);
            _isObj.Add(false);
            return this;
        }

        public JsonOut EndArr() => End();

        public JsonOut Key(string name)
        {
            Sep();
            Quote(name);
            _sb.Append(':');
            _afterKey = true;
            return this;
        }

        public JsonOut Str(string? value)
        {
            Sep();
            if (value == null)
            {
                _sb.Append("null");
            }
            else
            {
                Quote(value);
            }

            return this;
        }

        public JsonOut Num(int value)
        {
            Sep();
            _sb.Append(value.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public JsonOut Num(long value)
        {
            Sep();
            _sb.Append(value.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public JsonOut Num(Fx value, int decimals = 2)
        {
            Sep();
            _sb.Append(value.ToString(decimals));
            return this;
        }

        public JsonOut Bool(bool value)
        {
            Sep();
            _sb.Append(value ? "true" : "false");
            return this;
        }

        public JsonOut Null()
        {
            Sep();
            _sb.Append("null");
            return this;
        }

        /// <summary>Writes pre-serialized JSON as a value.</summary>
        public JsonOut Raw(string json)
        {
            Sep();
            _sb.Append(json);
            return this;
        }

        public JsonOut Prop(string name, string? value) => Key(name).Str(value);

        public JsonOut Prop(string name, int value) => Key(name).Num(value);

        public JsonOut Prop(string name, long value) => Key(name).Num(value);

        public JsonOut Prop(string name, Fx value, int decimals = 2) => Key(name).Num(value, decimals);

        public JsonOut Prop(string name, bool value) => Key(name).Bool(value);

        public override string ToString() => _sb.ToString();

        private void Sep()
        {
            if (_afterKey)
            {
                _afterKey = false;
                return;
            }

            if (_first.Count == 0)
            {
                return;
            }

            if (_first[_first.Count - 1])
            {
                _first[_first.Count - 1] = false;
            }
            else
            {
                _sb.Append(',');
            }
        }

        private void Quote(string s)
        {
            _sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': _sb.Append("\\\""); break;
                    case '\\': _sb.Append("\\\\"); break;
                    case '\n': _sb.Append("\\n"); break;
                    case '\r': _sb.Append("\\r"); break;
                    case '\t': _sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            _sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            _sb.Append(c);
                        }

                        break;
                }
            }

            _sb.Append('"');
        }
    }

    /// <summary>Parsed JSON value: object (ordinal keys, insertion order kept), array, string, number, bool or null.</summary>
    internal sealed class JsonValue
    {
        public static readonly JsonValue NullValue = new JsonValue(JsonKind.Null);

        private JsonValue(JsonKind kind)
        {
            Kind = kind;
        }

        public JsonKind Kind { get; }

        public string Text { get; private set; } = string.Empty;

        public long Number { get; private set; }

        /// <summary>Source text of a number (kept for re-serialization).</summary>
        public string NumberText { get; private set; } = "0";

        public bool Flag { get; private set; }

        public List<JsonValue> Items { get; } = new List<JsonValue>();

        public List<KeyValuePair<string, JsonValue>> Members { get; } = new List<KeyValuePair<string, JsonValue>>();

        public JsonValue this[string key]
        {
            get
            {
                for (int i = 0; i < Members.Count; i++)
                {
                    if (string.Equals(Members[i].Key, key, StringComparison.Ordinal))
                    {
                        return Members[i].Value;
                    }
                }

                return NullValue;
            }
        }

        public bool IsNull => Kind == JsonKind.Null;

        public string? Str(string key)
        {
            JsonValue v = this[key];
            return v.Kind == JsonKind.String ? v.Text : v.Kind == JsonKind.Number ? v.Number.ToString(CultureInfo.InvariantCulture) : null;
        }

        public int Int(string key, int fallback = 0)
        {
            JsonValue v = this[key];
            if (v.Kind == JsonKind.Number)
            {
                return (int)v.Number;
            }

            return v.Kind == JsonKind.String && int.TryParse(v.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : fallback;
        }

        public bool Bool(string key, bool fallback = false)
        {
            JsonValue v = this[key];
            return v.Kind == JsonKind.Bool ? v.Flag : fallback;
        }

        public static JsonValue Parse(string text)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            int pos = 0;
            JsonValue v = ParseValue(text, ref pos);
            SkipWs(text, ref pos);
            if (pos != text.Length)
            {
                throw new FormatException("trailing characters in JSON at " + pos.ToString(CultureInfo.InvariantCulture));
            }

            return v;
        }

        private static JsonValue ParseValue(string s, ref int p)
        {
            SkipWs(s, ref p);
            if (p >= s.Length)
            {
                throw new FormatException("unexpected end of JSON");
            }

            char c = s[p];
            if (c == '{')
            {
                var o = new JsonValue(JsonKind.Object);
                p++;
                SkipWs(s, ref p);
                if (p < s.Length && s[p] == '}')
                {
                    p++;
                    return o;
                }

                while (true)
                {
                    SkipWs(s, ref p);
                    string key = ParseString(s, ref p);
                    SkipWs(s, ref p);
                    Expect(s, ref p, ':');
                    o.Members.Add(new KeyValuePair<string, JsonValue>(key, ParseValue(s, ref p)));
                    SkipWs(s, ref p);
                    if (p < s.Length && s[p] == ',')
                    {
                        p++;
                        continue;
                    }

                    Expect(s, ref p, '}');
                    return o;
                }
            }

            if (c == '[')
            {
                var a = new JsonValue(JsonKind.Array);
                p++;
                SkipWs(s, ref p);
                if (p < s.Length && s[p] == ']')
                {
                    p++;
                    return a;
                }

                while (true)
                {
                    a.Items.Add(ParseValue(s, ref p));
                    SkipWs(s, ref p);
                    if (p < s.Length && s[p] == ',')
                    {
                        p++;
                        continue;
                    }

                    Expect(s, ref p, ']');
                    return a;
                }
            }

            if (c == '"')
            {
                return new JsonValue(JsonKind.String) { Text = ParseString(s, ref p) };
            }

            if (Match(s, ref p, "true"))
            {
                return new JsonValue(JsonKind.Bool) { Flag = true };
            }

            if (Match(s, ref p, "false"))
            {
                return new JsonValue(JsonKind.Bool) { Flag = false };
            }

            if (Match(s, ref p, "null"))
            {
                return NullValue;
            }

            int start = p;
            while (p < s.Length && "+-0123456789.eE".IndexOf(s[p]) >= 0)
            {
                p++;
            }

            if (start == p)
            {
                throw new FormatException("bad JSON value at " + start.ToString(CultureInfo.InvariantCulture));
            }

            // Integers only are needed by the shell (ids are strings); a fraction is truncated toward zero.
            string text = s.Substring(start, p - start);
            int cut = text.IndexOfAny(new[] { '.', 'e', 'E' });
            string whole = cut >= 0 ? text.Substring(0, cut) : text;
            long.TryParse(whole.Length == 0 || whole == "-" ? "0" : whole, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n);
            return new JsonValue(JsonKind.Number) { Number = n, NumberText = text };
        }

        private static string ParseString(string s, ref int p)
        {
            Expect(s, ref p, '"');
            var sb = new StringBuilder();
            while (p < s.Length)
            {
                char c = s[p++];
                if (c == '"')
                {
                    return sb.ToString();
                }

                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (p >= s.Length)
                {
                    break;
                }

                char e = s[p++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (p + 4 > s.Length)
                        {
                            throw new FormatException("bad \\u escape");
                        }

                        sb.Append((char)int.Parse(s.Substring(p, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        p += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }

            throw new FormatException("unterminated JSON string");
        }

        private static bool Match(string s, ref int p, string word)
        {
            if (string.CompareOrdinal(s, p, word, 0, word.Length) == 0)
            {
                p += word.Length;
                return true;
            }

            return false;
        }

        private static void Expect(string s, ref int p, char c)
        {
            if (p >= s.Length || s[p] != c)
            {
                throw new FormatException("expected '" + c + "' in JSON at " + p.ToString(CultureInfo.InvariantCulture));
            }

            p++;
        }

        private static void SkipWs(string s, ref int p)
        {
            while (p < s.Length && char.IsWhiteSpace(s[p]))
            {
                p++;
            }
        }
    }

    /// <summary>Kind of a <see cref="JsonValue"/>.</summary>
    internal enum JsonKind : byte
    {
        Null,
        Object,
        Array,
        String,
        Number,
        Bool,
    }
}

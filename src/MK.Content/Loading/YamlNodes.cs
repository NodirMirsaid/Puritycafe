using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Content.Dates;
using MK.Core;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Content.Loading
{
    /// <summary>File + diagnostics shared by all node wrappers of one YAML document.</summary>
    internal sealed class YamlFileContext
    {
        public YamlFileContext(string file, DiagnosticBag bag)
        {
            File = file;
            Bag = bag;
        }

        public string File { get; }

        public DiagnosticBag Bag { get; }
    }

    /// <summary>
    /// Thin, strict wrapper over a YamlDotNet node that reports schema problems with file, line and
    /// field path instead of throwing. Values are read as plain text and converted with
    /// invariant-culture, floating-point-free parsers.
    /// </summary>
    internal readonly struct YNode
    {
        public YNode(YamlNode? raw, string path, YamlFileContext ctx)
        {
            Raw = raw;
            Path = path;
            Ctx = ctx;
        }

        public YamlNode? Raw { get; }

        public string Path { get; }

        public YamlFileContext Ctx { get; }

        public int Line => Raw == null ? 0 : (int)Raw.Start.Line;

        /// <summary>Missing key, empty value, <c>~</c> or unquoted <c>null</c>.</summary>
        public bool IsNull
        {
            get
            {
                if (Raw == null)
                {
                    return true;
                }

                if (Raw is YamlScalarNode s && s.Style == ScalarStyle.Plain)
                {
                    string v = s.Value ?? string.Empty;
                    return v.Length == 0 || v == "~" || v == "null" || v == "Null" || v == "NULL";
                }

                return false;
            }
        }

        public void Error(string code, string message) => Ctx.Bag.Error(code, message, Ctx.File, Line, Path);

        public void Warning(string code, string message) => Ctx.Bag.Warning(code, message, Ctx.File, Line, Path);

        public YNode Child(YamlNode? raw, string pathSuffix) => new YNode(raw, Path + pathSuffix, Ctx);

        public string? AsString()
        {
            if (IsNull)
            {
                return null;
            }

            if (Raw is YamlScalarNode s)
            {
                return s.Value;
            }

            Error(LoadCodes.BadValue, "expected a text value");
            return null;
        }

        public bool? AsBool()
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            if (s == "true")
            {
                return true;
            }

            if (s == "false")
            {
                return false;
            }

            Error(LoadCodes.BadValue, "expected true or false, got '" + s + "'");
            return null;
        }

        public int? AsInt()
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            if (int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v))
            {
                return v;
            }

            Error(LoadCodes.BadValue, "expected an integer, got '" + s + "'");
            return null;
        }

        public Fx? AsFx()
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            if (Fx.TryParse(s, out Fx v))
            {
                return v;
            }

            Error(LoadCodes.BadValue, "expected a decimal number, got '" + s + "'");
            return null;
        }

        public GameDate? AsGameDate()
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            if (GameDate.TryParse(s, out GameDate d))
            {
                return d;
            }

            Error(LoadCodes.BadValue, "expected a Julian date YYYY-MM-DD, got '" + s + "'");
            return null;
        }

        public EdtfDate? AsEdtf()
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            if (EdtfParser.TryParse(s, out EdtfDate? d, out string? error))
            {
                return d;
            }

            Error("VAL-C25", "EDTF does not parse: " + error);
            return null;
        }

        public T? AsEnum<T>(params (string Name, T Value)[] options)
            where T : struct
        {
            string? s = AsString();
            if (s == null)
            {
                return null;
            }

            foreach (var (name, value) in options)
            {
                if (name == s)
                {
                    return value;
                }
            }

            var names = new string[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                names[i] = options[i].Name;
            }

            Error(LoadCodes.BadValue, "unexpected value '" + s + "', expected one of: " + string.Join(", ", names));
            return null;
        }

        public MapReader? AsMap()
        {
            if (IsNull)
            {
                return null;
            }

            if (Raw is YamlMappingNode map)
            {
                return new MapReader(map, Path, Ctx);
            }

            Error(LoadCodes.BadValue, "expected a mapping (key: value)");
            return null;
        }

        public IReadOnlyList<T> AsList<T>(Func<YNode, T?> read)
            where T : class
        {
            var result = new List<T>();
            foreach (YNode item in Items())
            {
                T? v = read(item);
                if (v != null)
                {
                    result.Add(v);
                }
            }

            return result;
        }

        public IReadOnlyList<T> AsValueList<T>(Func<YNode, T?> read)
            where T : struct
        {
            var result = new List<T>();
            foreach (YNode item in Items())
            {
                T? v = read(item);
                if (v != null)
                {
                    result.Add(v.Value);
                }
            }

            return result;
        }

        public IReadOnlyList<string> AsStringList() => AsList(n => n.AsString());

        public List<YNode> Items()
        {
            var items = new List<YNode>();
            if (IsNull)
            {
                return items;
            }

            if (Raw is YamlSequenceNode seq)
            {
                int i = 0;
                foreach (YamlNode child in seq.Children)
                {
                    items.Add(Child(child, "[" + i.ToString(CultureInfo.InvariantCulture) + "]"));
                    i++;
                }
            }
            else
            {
                Error(LoadCodes.BadValue, "expected a list");
            }

            return items;
        }
    }

    /// <summary>Reads a YAML mapping and reports unknown keys (the schema is closed).</summary>
    internal sealed class MapReader
    {
        private readonly YamlMappingNode _map;
        private readonly HashSet<string> _used = new HashSet<string>(StringComparer.Ordinal);

        public MapReader(YamlMappingNode map, string path, YamlFileContext ctx)
        {
            _map = map;
            Path = path;
            Ctx = ctx;
        }

        public string Path { get; private set; }

        public YamlFileContext Ctx { get; }

        public int Line => (int)_map.Start.Line;

        /// <summary>Appends a label (e.g. the record id) to the path used by later diagnostics.</summary>
        public void Label(string label) => Path = Path + "(" + label + ")";

        public YNode this[string key]
        {
            get
            {
                _used.Add(key);
                foreach (var pair in _map.Children)
                {
                    if (pair.Key is YamlScalarNode k && k.Value == key)
                    {
                        return new YNode(pair.Value, Path + "." + key, Ctx);
                    }
                }

                return new YNode(null, Path + "." + key, Ctx);
            }
        }

        public bool Has(string key) => !this[key].IsNull;

        public string RequiredString(string key)
        {
            YNode n = this[key];
            string? s = n.AsString();
            if (s == null || s.Trim().Length == 0)
            {
                Ctx.Bag.Error(LoadCodes.Required, "required field '" + key + "' is missing or empty", Ctx.File, n.Raw == null ? Line : n.Line, Path + "." + key);
                return string.Empty;
            }

            return s;
        }

        public T Required<T>(string key, Func<YNode, T?> read, T fallback)
            where T : struct
        {
            YNode n = this[key];
            if (n.IsNull)
            {
                Ctx.Bag.Error(LoadCodes.Required, "required field '" + key + "' is missing", Ctx.File, Line, Path + "." + key);
                return fallback;
            }

            return read(n) ?? fallback;
        }

        /// <summary>Era-keyed mapping such as <c>exists: { "867": true, "1066": false }</c>.</summary>
        public List<KeyValuePair<string, YNode>> EraMap(string key)
        {
            var result = new List<KeyValuePair<string, YNode>>();
            YNode n = this[key];
            if (n.IsNull)
            {
                return result;
            }

            if (n.Raw is YamlMappingNode map)
            {
                foreach (var pair in map.Children)
                {
                    string era = (pair.Key as YamlScalarNode)?.Value ?? string.Empty;
                    result.Add(new KeyValuePair<string, YNode>(era, n.Child(pair.Value, "." + era)));
                }
            }
            else
            {
                n.Error(LoadCodes.BadValue, "expected a mapping era → value, e.g. { \"867\": ... }");
            }

            return result;
        }

        /// <summary>Reports every key that was never read as an unknown field.</summary>
        public void Finish()
        {
            foreach (var pair in _map.Children)
            {
                string key = (pair.Key as YamlScalarNode)?.Value ?? "?";
                if (!_used.Contains(key))
                {
                    Ctx.Bag.Error(LoadCodes.UnknownField, "unknown field '" + key + "'", Ctx.File, (int)pair.Key.Start.Line, Path + "." + key);
                }
            }
        }
    }
}

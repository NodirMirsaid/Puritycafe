using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using YamlDotNet.RepresentationModel;

namespace MK.Sim.Life
{
    /// <summary>
    /// Strict reader of one YAML mapping for the life balance files (<c>demography.yaml</c>, <c>succession.yaml</c>):
    /// remembers the keys read, <see cref="Done"/> rejects the rest; numbers are parsed from decimal text straight into
    /// <see cref="Fx"/> (no floating point). Errors carry <c>file:line: path.key: message</c> and are built by the
    /// caller's exception factory.
    /// </summary>
    internal sealed class StrictYamlNode
    {
        private readonly YamlMappingNode _map;
        private readonly string _file;
        private readonly string _path;
        private readonly Func<string, Exception> _error;
        private readonly List<string> _read = new List<string>();

        public StrictYamlNode(YamlMappingNode map, string file, string path, Func<string, Exception> error)
        {
            _map = map;
            _file = file;
            _path = path;
            _error = error;
        }

        /// <summary>The keys of the mapping in file order.</summary>
        public List<string> Keys()
        {
            var keys = new List<string>();
            foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
            {
                keys.Add((kv.Key as YamlScalarNode)?.Value ?? string.Empty);
            }

            return keys;
        }

        public Exception Error(string key, string message)
        {
            int line = (int)_map.Start.Line;
            foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
            {
                if (kv.Key is YamlScalarNode k && k.Value == key)
                {
                    line = (int)kv.Value.Start.Line;
                }
            }

            return _error(_file + ":" + line.ToString(CultureInfo.InvariantCulture) + ": " + _path + key + ": " + message);
        }

        public bool Has(string key) => Find(key) != null;

        public string Str(string key)
        {
            if (!(Get(key) is YamlScalarNode s) || s.Value == null)
            {
                throw Error(key, "expected a scalar");
            }

            return s.Value;
        }

        public int Int(string key, int min, int max)
        {
            string s = Str(key);
            if (!int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) || v < min || v > max)
            {
                throw Error(key, "expected an integer in [" + min.ToString(CultureInfo.InvariantCulture) + ", " + max.ToString(CultureInfo.InvariantCulture) + "], got '" + s + "'");
            }

            return v;
        }

        public bool Bool(string key)
        {
            string s = Str(key);
            if (s == "true")
            {
                return true;
            }

            if (s == "false")
            {
                return false;
            }

            throw Error(key, "expected true or false");
        }

        public Fx Fraction(string key, Fx min, Fx max)
        {
            string s = Str(key);
            Fx v;
            try
            {
                v = Fx.Parse(s);
            }
            catch (FormatException)
            {
                throw Error(key, "expected a decimal number, got '" + s + "'");
            }

            if (v < min || v > max)
            {
                throw Error(key, "value " + s + " out of [" + min + ", " + max + "]");
            }

            return v;
        }

        public StrictYamlNode Sub(string key)
        {
            if (!(Get(key) is YamlMappingNode m))
            {
                throw Error(key, "expected a mapping");
            }

            return new StrictYamlNode(m, _file, _path + key + ".", _error);
        }

        public List<StrictYamlNode> List(string key)
        {
            if (!(Get(key) is YamlSequenceNode seq) || seq.Children.Count == 0)
            {
                throw Error(key, "expected a non-empty list");
            }

            var list = new List<StrictYamlNode>();
            for (int i = 0; i < seq.Children.Count; i++)
            {
                if (!(seq.Children[i] is YamlMappingNode m))
                {
                    throw Error(key, "item " + i.ToString(CultureInfo.InvariantCulture) + " is not a mapping");
                }

                list.Add(new StrictYamlNode(m, _file, _path + key + "[" + i.ToString(CultureInfo.InvariantCulture) + "].", _error));
            }

            return list;
        }

        public void Done()
        {
            foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
            {
                string k = (kv.Key as YamlScalarNode)?.Value ?? string.Empty;
                if (!_read.Contains(k))
                {
                    throw Error(k, "unknown key");
                }
            }
        }

        private YamlNode Get(string key)
        {
            YamlNode? n = Find(key);
            if (n == null)
            {
                throw Error(key, "is required");
            }

            return n;
        }

        private YamlNode? Find(string key)
        {
            foreach (KeyValuePair<YamlNode, YamlNode> kv in _map.Children)
            {
                if (kv.Key is YamlScalarNode k && k.Value == key)
                {
                    if (!_read.Contains(key))
                    {
                        _read.Add(key);
                    }

                    return kv.Value;
                }
            }

            return null;
        }
    }
}

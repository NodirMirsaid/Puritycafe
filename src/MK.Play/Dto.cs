using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using MK.Core;
using MK.Core.Entities;

namespace MK.Play
{
    /// <summary>
    /// Writes the read-only view objects of <c>MK.Sim.Views</c> (plain classes and structs with public properties) as JSON for
    /// the web shell. Property names become camel case; <see cref="Fx"/> becomes a number with 2 decimals; enums become
    /// their names; county and title handles become content ids (<c>cty.*</c>, <c>kgd.*</c>) and every other entity handle
    /// a packed id string; dates become <c>{days, text}</c>. Views are outside the world hash, so reflection here cannot
    /// change a game; property order is the declaration order of the type (stable across runs).
    /// </summary>
    public sealed partial class Session
    {
        private static readonly Dictionary<Type, PropertyInfo[]> PropCache = new Dictionary<Type, PropertyInfo[]>();

        internal void WriteDto(JsonOut o, object? value, int depth = 0)
        {
            if (value == null || depth > 8)
            {
                o.Null();
                return;
            }

            switch (value)
            {
                case string s: o.Str(s); return;
                case bool b: o.Bool(b); return;
                case int i: o.Num(i); return;
                case long l: o.Num(l); return;
                case short sh: o.Num(sh); return;
                case byte by: o.Num(by); return;
                case sbyte sb: o.Num(sb); return;
                case ushort us: o.Num(us); return;
                case uint ui: o.Num((long)ui); return;
                case ulong ul: o.Str(H(ul)); return;
                case Fx fx: o.Num(fx, 2); return;
                case GameDate d: o.Obj().Prop("days", d.Days).Prop("text", Ru.Date(d)).End(); return;
                case CountyId c: o.Str(c.IsNone ? null : CountyKey(c)); return;
                case TitleId t: o.Str(t.IsNone ? null : (Loaded.ContentId(t).Length > 0 ? Loaded.ContentId(t) : H(t.Packed))); return;
                case CharacterId ch: o.Str(ch.IsNone ? null : H(ch.Packed)); return;
                case HoldingId h: o.Str(h.IsNone ? null : H(h.Packed)); return;
                case ArmyId a: o.Str(a.IsNone ? null : H(a.Packed)); return;
                case WarId w: o.Str(w.IsNone ? null : H(w.Packed)); return;
                case HouseId ho: o.Str(ho.IsNone ? null : H(ho.Packed)); return;
                case DynastyId dy: o.Str(dy.IsNone ? null : H(dy.Packed)); return;
            }

            Type type = value.GetType();
            if (type.IsEnum)
            {
                o.Str(value.ToString());
                return;
            }

            if (value is IDictionary dict)
            {
                o.Obj();
                foreach (DictionaryEntry e in dict)
                {
                    o.Key(Convert.ToString(e.Key, CultureInfo.InvariantCulture) ?? string.Empty);
                    WriteDto(o, e.Value, depth + 1);
                }

                o.End();
                return;
            }

            if (value is IEnumerable list)
            {
                o.Arr();
                foreach (object? item in list)
                {
                    WriteDto(o, item, depth + 1);
                }

                o.End();
                return;
            }

            o.Obj();
            foreach (PropertyInfo p in Props(type))
            {
                object? v;
                try
                {
                    v = p.GetValue(value);
                }
                catch (TargetInvocationException)
                {
                    continue;
                }

                o.Key(Camel(p.Name));
                WriteDto(o, v, depth + 1);
            }

            o.End();
        }

        internal string Dto(object? value)
        {
            var o = new JsonOut();
            WriteDto(o, value);
            return o.ToString();
        }

        private static PropertyInfo[] Props(Type type)
        {
            lock (PropCache)
            {
                if (!PropCache.TryGetValue(type, out PropertyInfo[]? props))
                {
                    var keep = new List<PropertyInfo>();
                    foreach (PropertyInfo p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        // The setup and the lines of a forecast are the whole rule book: the views write their parts by hand.
                        if (p.GetIndexParameters().Length == 0 && p.CanRead && p.PropertyType != typeof(MK.Sim.War.LineSetup) && p.PropertyType != typeof(MK.Sim.War.LineState))
                        {
                            keep.Add(p);
                        }
                    }

                    keep.Sort((a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
                    props = keep.ToArray();
                    PropCache[type] = props;
                }

                return props;
            }
        }

        private static string Camel(string name) => name.Length == 0 || char.IsLower(name[0]) ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);
    }
}

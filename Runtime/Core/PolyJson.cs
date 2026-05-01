using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace LELWare.Poly.Core
{
    /// <summary>
    /// Lightweight JSON serializer with no external dependencies.
    /// Pretty-printed output for clean git diffs.
    /// Supports: primitives, enums, strings, structs, classes, List, Dictionary,
    /// arrays, Unity value types, and arbitrarily nested objects.
    /// </summary>
    public static class PolyJson
    {
        private const int MaxDepth = 32;

        // ── Public API ────────────────────────────────────────────────────

        public static string Serialize(object obj)
        {
            var sb = new StringBuilder();
            Write(sb, obj, 0);
            return sb.ToString();
        }

        public static object Deserialize(string json, Type type)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Trim() == "null") return null;
            int pos = 0;
            return ReadValue(json, ref pos, type);
        }

        // ── GetFields: returns all serializable instance fields of a type ─

        public static FieldInfo[] GetFields(Type type)
        {
            var result = new List<FieldInfo>();
            var t = type;
            while (t != null && t != typeof(object))
            {
                foreach (var f in t.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.IsStatic) continue;
                    if (f.IsPublic && !f.IsInitOnly && !f.IsDefined(typeof(NonSerializedAttribute)))
                        result.Add(f);
                    else if (!f.IsPublic && f.IsDefined(typeof(SerializeField)))
                        result.Add(f);
                }
                t = t.BaseType;
            }
            return result.ToArray();
        }

        // ══════════════════════════════════════════════════════════════════
        //  WRITE
        // ══════════════════════════════════════════════════════════════════

        private static void Write(StringBuilder sb, object obj, int depth)
        {
            if (depth > MaxDepth || obj == null) { sb.Append("null"); return; }

            var type = obj.GetType();

            if (obj is bool   b) { sb.Append(b ? "true" : "false"); return; }
            if (obj is string s) { WriteString(sb, s); return; }
            if (obj is char   c) { WriteString(sb, c.ToString()); return; }
            if (IsNumeric(type)) { sb.Append(Convert.ToString(obj, CultureInfo.InvariantCulture)); return; }
            if (type.IsEnum)     { WriteString(sb, obj.ToString()); return; }

            if (obj is Vector2    v2)  { sb.Append($"{{\"x\":{F(v2.x)},\"y\":{F(v2.y)}}}"); return; }
            if (obj is Vector3    v3)  { sb.Append($"{{\"x\":{F(v3.x)},\"y\":{F(v3.y)},\"z\":{F(v3.z)}}}"); return; }
            if (obj is Vector4    v4)  { sb.Append($"{{\"x\":{F(v4.x)},\"y\":{F(v4.y)},\"z\":{F(v4.z)},\"w\":{F(v4.w)}}}"); return; }
            if (obj is Quaternion q)   { sb.Append($"{{\"x\":{F(q.x)},\"y\":{F(q.y)},\"z\":{F(q.z)},\"w\":{F(q.w)}}}"); return; }
            if (obj is Color      col) { sb.Append($"{{\"r\":{F(col.r)},\"g\":{F(col.g)},\"b\":{F(col.b)},\"a\":{F(col.a)}}}"); return; }
            if (obj is Color32    c32) { sb.Append($"{{\"r\":{c32.r},\"g\":{c32.g},\"b\":{c32.b},\"a\":{c32.a}}}"); return; }
            if (obj is Rect       r)   { sb.Append($"{{\"x\":{F(r.x)},\"y\":{F(r.y)},\"w\":{F(r.width)},\"h\":{F(r.height)}}}"); return; }
            if (obj is Bounds     bnd) { sb.Append($"{{\"cx\":{F(bnd.center.x)},\"cy\":{F(bnd.center.y)},\"cz\":{F(bnd.center.z)},\"ex\":{F(bnd.extents.x)},\"ey\":{F(bnd.extents.y)},\"ez\":{F(bnd.extents.z)}}}"); return; }

            if (obj is IDictionary dict) { WriteDict(sb, dict, depth); return; }
            if (obj is IList       list) { WriteList(sb, list, depth); return; }

            WriteObject(sb, obj, type, depth);
        }

        private static void WriteObject(StringBuilder sb, object obj, Type type, int depth)
        {
            var fields  = GetFields(type);
            var ind     = Indent(depth + 1);
            var closInd = Indent(depth);
            sb.Append("{\n");
            bool first = true;
            foreach (var f in fields)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append(ind);
                WriteString(sb, f.Name);
                sb.Append(": ");
                Write(sb, f.GetValue(obj), depth + 1);
            }
            sb.Append('\n').Append(closInd).Append('}');
        }

        private static void WriteList(StringBuilder sb, IList list, int depth)
        {
            var ind = Indent(depth + 1); var closInd = Indent(depth);
            sb.Append("[\n");
            for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(",\n"); sb.Append(ind); Write(sb, list[i], depth + 1); }
            sb.Append('\n').Append(closInd).Append(']');
        }

        private static void WriteDict(StringBuilder sb, IDictionary dict, int depth)
        {
            var ind = Indent(depth + 1); var ind2 = Indent(depth + 2); var closInd = Indent(depth);
            sb.Append("[\n");
            bool first = true;
            foreach (DictionaryEntry entry in dict)
            {
                if (!first) sb.Append(",\n"); first = false;
                sb.Append(ind).Append("{\n");
                sb.Append(ind2); WriteString(sb, "key");   sb.Append(": "); Write(sb, entry.Key,   depth + 2); sb.Append(",\n");
                sb.Append(ind2); WriteString(sb, "value"); sb.Append(": "); Write(sb, entry.Value, depth + 2); sb.Append('\n');
                sb.Append(ind).Append('}');
            }
            sb.Append('\n').Append(closInd).Append(']');
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char ch in s) switch (ch)
            {
                case '"':  sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n");  break;
                case '\r': sb.Append("\\r");  break;
                case '\t': sb.Append("\\t");  break;
                default:   sb.Append(ch);     break;
            }
            sb.Append('"');
        }

        // ══════════════════════════════════════════════════════════════════
        //  READ
        // ══════════════════════════════════════════════════════════════════

        private static object ReadValue(string j, ref int p, Type t)
        {
            Skip(j, ref p);
            if (p >= j.Length) return Default(t);
            char ch = j[p];
            if (ch == 'n') { p += 4; return null; }
            if (ch == 't') { p += 4; return true; }
            if (ch == 'f') { p += 5; return false; }
            if (ch == '"') return ReadString(j, ref p, t);
            if (ch == '[') return ReadArray(j, ref p, t);
            if (ch == '{') return ReadObject(j, ref p, t);
            if (ch == '-' || char.IsDigit(ch)) return ReadNumber(j, ref p, t);
            p++;
            return Default(t);
        }

        private static string ReadRawString(string j, ref int p)
        {
            p++;
            var sb = new StringBuilder();
            while (p < j.Length)
            {
                char c = j[p++];
                if (c == '"') break;
                if (c == '\\' && p < j.Length) { char e = j[p++]; switch (e) { case '"': sb.Append('"'); break; case '\\': sb.Append('\\'); break; case 'n': sb.Append('\n'); break; case 'r': sb.Append('\r'); break; case 't': sb.Append('\t'); break; default: sb.Append(e); break; } }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static object ReadString(string j, ref int p, Type t)
        {
            string raw = ReadRawString(j, ref p);
            if (t == null || t == typeof(string)) return raw;
            if (t == typeof(char) && raw.Length > 0) return raw[0];
            if (t.IsEnum) { try { return Enum.Parse(t, raw, true); } catch { return Default(t); } }
            return raw;
        }

        private static object ReadNumber(string j, ref int p, Type t)
        {
            int start = p;
            while (p < j.Length && "0123456789.-+eE".IndexOf(j[p]) >= 0) p++;
            return ConvertNumber(j.Substring(start, p - start), t);
        }

        private static object ReadObject(string j, ref int p, Type t)
        {
            p++;
            if (t == typeof(Vector2))    return ReadVec(j, ref p, k => k == "x", k => k == "y");
            if (t == typeof(Vector3))    { var d = ReadKVDict(j, ref p); return new Vector3(F(d,"x"), F(d,"y"), F(d,"z")); }
            if (t == typeof(Vector4))    { var d = ReadKVDict(j, ref p); return new Vector4(F(d,"x"), F(d,"y"), F(d,"z"), F(d,"w")); }
            if (t == typeof(Quaternion)) { var d = ReadKVDict(j, ref p); return new Quaternion(F(d,"x"), F(d,"y"), F(d,"z"), F(d,"w")); }
            if (t == typeof(Color))      { var d = ReadKVDict(j, ref p); return new Color(F(d,"r"), F(d,"g"), F(d,"b"), F(d,"a")); }
            if (t == typeof(Color32))    { var d = ReadKVDict(j, ref p); return new Color32((byte)I(d,"r"), (byte)I(d,"g"), (byte)I(d,"b"), (byte)I(d,"a")); }
            if (t == typeof(Rect))       { var d = ReadKVDict(j, ref p); return new Rect(F(d,"x"), F(d,"y"), F(d,"w"), F(d,"h")); }
            if (t == typeof(Bounds))     { var d = ReadKVDict(j, ref p); return new Bounds(new Vector3(F(d,"cx"),F(d,"cy"),F(d,"cz")), new Vector3(F(d,"ex")*2,F(d,"ey")*2,F(d,"ez")*2)); }

            if (t != null && typeof(IDictionary).IsAssignableFrom(t)) { SkipObjectBody(j, ref p); return CreateInstance(t); }

            object inst = t != null ? CreateInstance(t) : null;
            if (inst == null) { SkipObjectBody(j, ref p); return null; }

            var map = BuildFieldMap(t);
            while (p < j.Length)
            {
                Skip(j, ref p);
                if (p >= j.Length || j[p] == '}') { p++; break; }
                if (j[p] == ',') { p++; continue; }
                string key = ReadRawString(j, ref p);
                Skip(j, ref p);
                if (p < j.Length && j[p] == ':') p++;
                if (map.TryGetValue(key, out var fi)) { try { fi.SetValue(inst, ReadValue(j, ref p, fi.FieldType)); } catch { SkipValue(j, ref p); } }
                else SkipValue(j, ref p);
            }
            return inst;
        }

        private static object ReadArray(string j, ref int p, Type t)
        {
            p++;
            if (t != null && typeof(IDictionary).IsAssignableFrom(t)) return ReadDictFromArray(j, ref p, t);
            Type elem = ElemType(t);
            var items = new List<object>();
            while (p < j.Length) { Skip(j, ref p); if (p >= j.Length || j[p] == ']') { p++; break; } if (j[p] == ',') { p++; continue; } items.Add(ReadValue(j, ref p, elem ?? typeof(object))); }
            return BuildCollection(t, elem, items);
        }

        private static object ReadDictFromArray(string j, ref int p, Type t)
        {
            var args = t.GetGenericArguments();
            var kt = args.Length > 0 ? args[0] : typeof(object);
            var vt = args.Length > 1 ? args[1] : typeof(object);
            var dict = (IDictionary)CreateInstance(t);
            if (dict == null) { SkipUntil(j, ref p, ']'); p++; return null; }
            while (p < j.Length)
            {
                Skip(j, ref p);
                if (p >= j.Length || j[p] == ']') { p++; break; }
                if (j[p] == ',') { p++; continue; }
                if (j[p] == '{')
                {
                    p++;
                    object k = null, v = null;
                    for (int i = 0; i < 2; i++) { Skip(j, ref p); if (p >= j.Length || j[p] == '}') break; if (j[p] == ',') { p++; Skip(j, ref p); } string fn = ReadRawString(j, ref p); Skip(j, ref p); if (p < j.Length && j[p] == ':') p++; if (fn == "key") k = ReadValue(j, ref p, kt); else if (fn == "value") v = ReadValue(j, ref p, vt); else SkipValue(j, ref p); }
                    Skip(j, ref p); if (p < j.Length && j[p] == '}') p++;
                    if (k != null) dict[k] = v;
                }
                else SkipValue(j, ref p);
            }
            return dict;
        }

        // ── Unity struct helpers ──────────────────────────────────────────

        private static object ReadVec(string j, ref int p, Func<string,bool> xk, Func<string,bool> yk)
        {
            var d = ReadKVDict(j, ref p);
            return new Vector2(F(d,"x"), F(d,"y"));
        }

        private static Dictionary<string,string> ReadKVDict(string j, ref int p)
        {
            var result = new Dictionary<string,string>();
            while (p < j.Length) { Skip(j,ref p); if (p >= j.Length || j[p] == '}') { p++; break; } if (j[p] == ',') { p++; continue; } string key = ReadRawString(j,ref p); Skip(j,ref p); if (p < j.Length && j[p] == ':') p++; Skip(j,ref p); int start = p; SkipValue(j,ref p); result[key] = j.Substring(start, p-start).Trim().Trim('"'); }
            return result;
        }

        private static float F(Dictionary<string,string> d, string k) =>
            d.TryGetValue(k, out var s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        private static int I(Dictionary<string,string> d, string k) =>
            d.TryGetValue(k, out var s) && int.TryParse(s, out int v) ? v : 0;
        private static string F(float f) => f.ToString("G9", CultureInfo.InvariantCulture);

        // ── Skip helpers ──────────────────────────────────────────────────

        private static void Skip(string j, ref int p) { while (p < j.Length && char.IsWhiteSpace(j[p])) p++; }

        private static void SkipValue(string j, ref int p)
        {
            Skip(j, ref p);
            if (p >= j.Length) return;
            char ch = j[p];
            if (ch == '"') { ReadRawString(j, ref p); return; }
            if (ch == '{') { p++; SkipObjectBody(j, ref p); return; }
            if (ch == '[') { p++; SkipArrayBody(j, ref p); return; }
            while (p < j.Length && j[p] != ',' && j[p] != '}' && j[p] != ']') p++;
        }

        private static void SkipObjectBody(string j, ref int p) { int d = 1; while (p < j.Length && d > 0) { char c = j[p++]; if (c == '"') { p--; ReadRawString(j, ref p); } else if (c == '{') d++; else if (c == '}') d--; } }
        private static void SkipArrayBody(string j, ref int p)  { int d = 1; while (p < j.Length && d > 0) { char c = j[p++]; if (c == '"') { p--; ReadRawString(j, ref p); } else if (c == '[') d++; else if (c == ']') d--; } }
        private static void SkipUntil(string j, ref int p, char stop) { while (p < j.Length && j[p] != stop) p++; }

        // ── Conversion helpers ────────────────────────────────────────────

        private static object ConvertNumber(string raw, Type t)
        {
            var inv = CultureInfo.InvariantCulture;
            try
            {
                if (t == typeof(int)    || t == typeof(int?))    return int.Parse(raw, inv);
                if (t == typeof(float)  || t == typeof(float?))  return float.Parse(raw, NumberStyles.Float, inv);
                if (t == typeof(double) || t == typeof(double?)) return double.Parse(raw, NumberStyles.Float, inv);
                if (t == typeof(long)   || t == typeof(long?))   return long.Parse(raw, inv);
                if (t == typeof(byte))    return byte.Parse(raw, inv);
                if (t == typeof(short))   return short.Parse(raw, inv);
                if (t == typeof(uint))    return uint.Parse(raw, inv);
                if (t == typeof(ulong))   return ulong.Parse(raw, inv);
                if (t == typeof(decimal)) return decimal.Parse(raw, inv);
                return raw.Contains('.') ? (object)double.Parse(raw, NumberStyles.Float, inv) : long.Parse(raw, inv);
            }
            catch { return Default(t); }
        }

        private static bool IsNumeric(Type t) =>
            t == typeof(byte) || t == typeof(sbyte) || t == typeof(short) || t == typeof(ushort) ||
            t == typeof(int)  || t == typeof(uint)  || t == typeof(long)  || t == typeof(ulong)  ||
            t == typeof(float) || t == typeof(double) || t == typeof(decimal);

        private static object Default(Type t) { if (t == null) return null; try { return t.IsValueType ? Activator.CreateInstance(t) : null; } catch { return null; } }
        private static object CreateInstance(Type t) { try { return t == typeof(string) ? "" : Activator.CreateInstance(t); } catch { return null; } }

        private static Dictionary<string, FieldInfo> BuildFieldMap(Type type)
        {
            var map = new Dictionary<string, FieldInfo>();
            foreach (var f in GetFields(type)) map.TryAdd(f.Name, f);
            return map;
        }

        private static Type ElemType(Type col)
        {
            if (col == null) return null;
            if (col.IsArray) return col.GetElementType();
            var args = col.GetGenericArguments();
            return args.Length > 0 ? args[0] : null;
        }

        private static object BuildCollection(Type t, Type elem, List<object> items)
        {
            if (t == null) return items;
            if (t.IsArray) { var arr = Array.CreateInstance(elem ?? typeof(object), items.Count); for (int i = 0; i < items.Count; i++) arr.SetValue(items[i], i); return arr; }
            if (typeof(IList).IsAssignableFrom(t)) { var list = (IList)CreateInstance(t); if (list == null) return null; foreach (var item in items) list.Add(item); return list; }
            return null;
        }

        private static string Indent(int depth) => new(' ', depth * 2);
    }
}

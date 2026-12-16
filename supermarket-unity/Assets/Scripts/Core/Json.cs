// Small JSON reader for the exported game data (no package dependencies).
// Parse() gives a JNode tree: objects, arrays, numbers, strings, booleans and null.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Supermarket
{
    public sealed class JNode
    {
        public enum Kind { Null, Bool, Number, String, Array, Object }

        public static readonly JNode NullNode = new JNode(Kind.Null);

        public readonly Kind kind;
        public double num;
        public bool flag;
        public string str;
        public List<JNode> list;
        public Dictionary<string, JNode> obj;

        JNode(Kind k) { kind = k; }

        public bool IsNull => kind == Kind.Null;
        public int Count => kind == Kind.Array ? list.Count : kind == Kind.Object ? obj.Count : 0;

        public JNode this[string key]
        {
            get
            {
                if (kind == Kind.Object && obj.TryGetValue(key, out var v)) return v;
                return NullNode;
            }
        }

        public JNode this[int i]
        {
            get
            {
                if (kind == Kind.Array && i >= 0 && i < list.Count) return list[i];
                return NullNode;
            }
        }

        public bool Has(string key) => kind == Kind.Object && obj.ContainsKey(key) && !obj[key].IsNull;
        public float F(float def = 0f) => kind == Kind.Number ? (float)num : def;
        public double D(double def = 0) => kind == Kind.Number ? num : def;
        public int I(int def = 0) => kind == Kind.Number ? (int)Math.Round(num) : def;
        public bool B(bool def = false) => kind == Kind.Bool ? flag : def;
        public string S(string def = null) => kind == Kind.String ? str : kind == Kind.Number ? num.ToString(CultureInfo.InvariantCulture) : def;
        public IEnumerable<JNode> Items => kind == Kind.Array ? list : (IEnumerable<JNode>)Array.Empty<JNode>();
        public IEnumerable<KeyValuePair<string, JNode>> Pairs => kind == Kind.Object ? obj : (IEnumerable<KeyValuePair<string, JNode>>)Array.Empty<KeyValuePair<string, JNode>>();

        public float[] Floats()
        {
            if (kind != Kind.Array) return Array.Empty<float>();
            var a = new float[list.Count];
            for (int i = 0; i < a.Length; i++) a[i] = list[i].F();
            return a;
        }

        public string[] Strings()
        {
            if (kind != Kind.Array) return Array.Empty<string>();
            var a = new string[list.Count];
            for (int i = 0; i < a.Length; i++) a[i] = list[i].S();
            return a;
        }

        // ------------------------------------------------------------------ writing (saves)
        public static JNode Obj() => new JNode(Kind.Object) { obj = new Dictionary<string, JNode>() };
        public static JNode Arr() => new JNode(Kind.Array) { list = new List<JNode>() };
        public static JNode Of(double v) => new JNode(Kind.Number) { num = v };
        public static JNode Of(bool v) => new JNode(Kind.Bool) { flag = v };
        public static JNode Of(string v) => v == null ? NullNode : new JNode(Kind.String) { str = v };
        public JNode Set(string key, JNode v) { obj[key] = v ?? NullNode; return this; }
        public JNode Add(JNode v) { list.Add(v ?? NullNode); return this; }

        public override string ToString()
        {
            var sb = new StringBuilder();
            Write(sb);
            return sb.ToString();
        }

        void Write(StringBuilder sb)
        {
            switch (kind)
            {
                case Kind.Null: sb.Append("null"); break;
                case Kind.Bool: sb.Append(flag ? "true" : "false"); break;
                case Kind.Number: sb.Append(num.ToString("R", CultureInfo.InvariantCulture)); break;
                case Kind.String: WriteString(sb, str); break;
                case Kind.Array:
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); list[i].Write(sb); }
                    sb.Append(']');
                    break;
                case Kind.Object:
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in obj)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        WriteString(sb, kv.Key);
                        sb.Append(':');
                        kv.Value.Write(sb);
                    }
                    sb.Append('}');
                    break;
            }
        }

        static void WriteString(StringBuilder sb, string s)
        {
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
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ------------------------------------------------------------------ parsing
        public static JNode Parse(string text)
        {
            int i = 0;
            var n = ParseValue(text, ref i);
            return n;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static JNode ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return NullNode;
            char c = s[i];
            if (c == '{')
            {
                i++;
                var o = Obj();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (i < s.Length)
                {
                    SkipWs(s, ref i);
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    o.obj[key] = ParseValue(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                }
                return o;
            }
            if (c == '[')
            {
                i++;
                var a = Arr();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (i < s.Length)
                {
                    a.list.Add(ParseValue(s, ref i));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                }
                return a;
            }
            if (c == '"') return new JNode(Kind.String) { str = ParseString(s, ref i) };
            if (c == 't' && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return Of(true); }
            if (c == 'f' && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return Of(false); }
            if (c == 'n' && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return NullNode; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
            return Of(d);
        }

        static string ParseString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') return "";
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 <= s.Length)
                            {
                                sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}

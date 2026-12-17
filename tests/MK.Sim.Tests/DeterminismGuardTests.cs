using System.Text;
using System.Text.RegularExpressions;

namespace MK.Sim.Tests;

/// <summary>
/// Source scan standing in for the LOC001/LOC003-style Roslyn analyzers until they exist (08 SIM-08):
/// forbidden APIs must not appear in code under src/ (comments and string literals are ignored).
/// A second scan (R-09) covers the simulation core (MK.Core, MK.Sim): no enumeration of
/// <c>Dictionary</c>/<c>HashSet</c> (foreach, <c>.Keys</c>, <c>.Values</c>, order-sensitive LINQ) and no
/// sort without an explicit comparer (<c>List.Sort()</c>, one-argument <c>Array.Sort</c>,
/// <c>OrderBy</c>/<c>ThenBy</c> without a comparer argument), and no process-randomised hash
/// (<c>x.GetHashCode()</c>, <c>System.HashCode</c>). An enumeration that is re-sorted in the same chain
/// (<c>d.Keys.OrderBy(k =&gt; k, cmp)</c>) or fed to a <c>Sorted*</c> constructor is accepted.
/// </summary>
public class DeterminismGuardTests
{
    private static readonly (string Rule, Regex Pattern)[] Forbidden =
    {
        ("float", new Regex(@"\bfloat\b|\bSystem\.Single\b|\bMathF\b|\bConvert\.ToSingle\b")),
        ("double", new Regex(@"\bdouble\b|\bSystem\.Double\b|\bConvert\.ToDouble\b|\bMath\.(Sqrt|Pow|Exp|Log|Sin|Cos|Round|Floor|Ceiling)\b")),
        ("decimal", new Regex(@"\bdecimal\b|\bSystem\.Decimal\b")),
        ("System.Random", new Regex(@"\bnew\s+Random\s*\(|System\.Random\b|\bRandom\.Shared\b")),
        ("wall clock", new Regex(@"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b|\bStopwatch\b|\bEnvironment\.TickCount")),
        ("UnityEngine", new Regex(@"\bUnityEngine\b")),
        ("string hash", new Regex(@"\bStringComparer\.\w+\.GetHashCode\b|\.GetHashCode\(\s*StringComparison")),
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MedievalKingdoms.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("MedievalKingdoms.sln not found");
    }

    /// <summary>Removes comments, string and char literals (keeps newlines so line numbers survive).</summary>
    internal static string StripCommentsAndStrings(string src)
    {
        var sb = new StringBuilder(src.Length);
        int i = 0;
        while (i < src.Length)
        {
            char c = src[i];
            char n = i + 1 < src.Length ? src[i + 1] : '\0';
            if (c == '/' && n == '/')
            {
                while (i < src.Length && src[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && n == '*')
            {
                i += 2;
                while (i < src.Length && !(src[i] == '*' && i + 1 < src.Length && src[i + 1] == '/'))
                {
                    if (src[i] == '\n')
                    {
                        sb.Append('\n');
                    }

                    i++;
                }

                i += 2;
            }
            else if (c == '"' || (c == '@' && n == '"') || (c == '$' && n == '"') || (c == '$' && n == '@') || (c == '@' && n == '$'))
            {
                bool verbatim = false;
                while (src[i] != '"')
                {
                    verbatim |= src[i] == '@';
                    i++;
                }

                i++;
                while (i < src.Length)
                {
                    if (verbatim && src[i] == '"' && i + 1 < src.Length && src[i + 1] == '"')
                    {
                        i += 2;
                        continue;
                    }

                    if (!verbatim && src[i] == '\\')
                    {
                        i += 2;
                        continue;
                    }

                    if (src[i] == '"')
                    {
                        i++;
                        break;
                    }

                    if (src[i] == '\n')
                    {
                        sb.Append('\n');
                    }

                    i++;
                }

                sb.Append("\"\"");
            }
            else if (c == '\'')
            {
                i++;
                while (i < src.Length && src[i] != '\'')
                {
                    i += src[i] == '\\' ? 2 : 1;
                }

                i++;
                sb.Append("' '");
            }
            else
            {
                sb.Append(c);
                i++;
            }
        }

        return sb.ToString();
    }

    /// <summary>Projects whose code is part of the deterministic simulation (07 §4.4 rules 4 and 6).</summary>
    private static readonly string[] SimCoreProjects = { "MK.Core", "MK.Sim" };

    /// <summary>Hash-ordered collection types (enumeration order is unspecified across runtimes).</summary>
    private static readonly Regex HashType = new(@"^(?:Dictionary|HashSet|IDictionary|IReadOnlyDictionary|ISet|IReadOnlySet|ConcurrentDictionary)\s*<");

    private static readonly Regex HashInitializer = new(@"^\s*new\s+(?:Dictionary|HashSet|ConcurrentDictionary)\s*<");

    /// <summary>
    /// A declaration of a field, property, local or parameter: <c>Type Name</c> followed by one of
    /// <c>= ; , ) =&gt; {</c>. Generic arguments may nest one level deep.
    /// </summary>
    private static readonly Regex Declaration = new(@"(?<type>\b[A-Za-z_][\w.]*(?:\s*<(?:[^<>;(){}=]|<[^<>;(){}=]*>)*>)?(?:\[\])?\??)\s+(?<name>@?[A-Za-z_]\w*)\s*(?<after>==|=>|[=;,){])");

    /// <summary>Words that can precede an identifier without declaring it.</summary>
    private static readonly HashSet<string> NotATypeWords = new(StringComparer.Ordinal)
    {
        "in", "is", "as", "return", "new", "out", "ref", "else", "case", "await", "throw", "yield", "goto", "using", "when", "and", "or", "not", "where", "select", "from", "orderby", "on", "equals", "by", "into", "let",
    };

    /// <summary>LINQ operators whose result depends on the enumeration order.</summary>
    private const string OrderSensitiveLinq = "Select|SelectMany|Where|ToList|ToArray|First|FirstOrDefault|Last|LastOrDefault|Single|SingleOrDefault|Aggregate|Take|TakeWhile|Skip|SkipWhile|ElementAt|ElementAtOrDefault|GetEnumerator|CopyTo|Zip|Concat|Distinct|Reverse|ToDictionary|ToLookup|GroupBy";

    private static readonly Regex SortCall = new(@"(?:\.(?<op>Sort|OrderBy|OrderByDescending|ThenBy|ThenByDescending)|\bArray\.(?<op>Sort))\s*\(");

    /// <summary>
    /// Process-randomised hashes (07 §4.4): any <c>x.GetHashCode(...)</c> call (string hashes differ per
    /// process; object hashes per runtime) and <c>System.HashCode</c> (random per-process seed). Declaring
    /// <c>override int GetHashCode()</c> on a value type is fine and is not matched (no receiver).
    /// </summary>
    private static readonly Regex RandomisedHash = new(@"\.\s*GetHashCode\s*\(|\bHashCode\s*\.\s*(?:Combine|Add)\b|\bnew\s+(?:System\.)?HashCode\s*\(");

    /// <summary>A sort or a sorted container that restores a total order downstream of an unordered enumeration.</summary>
    private static readonly Regex OrderedChainStep = new(@"^\s*\.\s*(?:OrderBy|OrderByDescending)\s*\(");

    private static readonly Regex SortedContainerBefore = new(@"\bnew\s+Sorted(?:Set|List|Dictionary)\s*<[^;{}]*\(\s*(?:this\s*\.\s*)?$");

    /// <summary>
    /// True when the enumeration that ends at <paramref name="end"/> is re-ordered before it is consumed:
    /// a later step of the same member-access chain is <c>OrderBy</c>/<c>OrderByDescending</c> (whose
    /// comparer the sort scan checks separately), or the receiver is the argument of a <c>Sorted*</c>
    /// constructor. Review s3/pipeline: without this the correct idiom <c>d.Keys.OrderBy(k =&gt; k,
    /// StringComparer.Ordinal)</c> was reported and nothing could silence it.
    /// </summary>
    private static bool IsReordered(string code, int recvStart, int end)
    {
        string before = code.Substring(System.Math.Max(0, recvStart - 200), recvStart - System.Math.Max(0, recvStart - 200));
        if (SortedContainerBefore.IsMatch(before))
        {
            return true;
        }

        int i = end;
        while (i < code.Length)
        {
            if (OrderedChainStep.IsMatch(code.Substring(i, System.Math.Min(64, code.Length - i))))
            {
                return true;
            }

            // Skip one chain step: whitespace, '.', an identifier, optional generic arguments and call parentheses.
            int j = i;
            while (j < code.Length && char.IsWhiteSpace(code[j]))
            {
                j++;
            }

            if (j >= code.Length || code[j] != '.')
            {
                return false;
            }

            j++;
            while (j < code.Length && (char.IsWhiteSpace(code[j]) || char.IsLetterOrDigit(code[j]) || code[j] == '_'))
            {
                j++;
            }

            if (j < code.Length && code[j] == '<')
            {
                int angle = 0;
                while (j < code.Length)
                {
                    angle += code[j] == '<' ? 1 : code[j] == '>' ? -1 : 0;
                    j++;
                    if (angle == 0 || code[j - 1] == ';')
                    {
                        break;
                    }
                }
            }

            if (j < code.Length && code[j] == '(')
            {
                int depth = 0;
                while (j < code.Length)
                {
                    depth += code[j] == '(' ? 1 : code[j] == ')' ? -1 : 0;
                    j++;
                    if (depth == 0)
                    {
                        break;
                    }
                }
            }

            if (j == i)
            {
                return false;
            }

            i = j;
        }

        return false;
    }

    /// <summary>
    /// Declarations in <paramref name="code"/> in source order: position, name and whether the declared
    /// type (or, for <c>var</c>, the initializer) is a hash-ordered collection.
    /// </summary>
    internal static List<(int Index, string Name, bool IsHash)> Declarations(string code)
    {
        var list = new List<(int Index, string Name, bool IsHash)>();
        foreach (Match m in Declaration.Matches(code))
        {
            string type = m.Groups["type"].Value;
            string after = m.Groups["after"].Value;
            if (NotATypeWords.Contains(type) || after == "==")
            {
                continue;
            }

            bool isHash = type == "var"
                ? after == "=" && HashInitializer.IsMatch(code.Substring(m.Index + m.Length))
                : HashType.IsMatch(type);
            list.Add((m.Index, m.Groups["name"].Value.TrimStart('@'), isHash));
        }

        return list;
    }

    /// <summary>
    /// True when the declaration of <paramref name="name"/> that is in scope at <paramref name="index"/>
    /// (approximated as the nearest preceding one, or the first one in the file for members declared
    /// below their use) is a hash-ordered collection.
    /// </summary>
    private static bool IsHashAt(List<(int Index, string Name, bool IsHash)> declarations, string name, int index)
    {
        (int Index, string Name, bool IsHash)? nearest = null;
        (int Index, string Name, bool IsHash)? first = null;
        foreach (var d in declarations)
        {
            if (d.Name != name)
            {
                continue;
            }

            first ??= d;
            if (d.Index < index)
            {
                nearest = d;
            }
        }

        return (nearest ?? first)?.IsHash == true;
    }

    /// <summary>
    /// Unordered enumerations and sorts without an explicit comparer in already stripped code.
    /// Returns (line, rule) pairs, line numbers 1-based.
    /// </summary>
    internal static List<(int Line, string Rule)> OrderingHits(string code)
    {
        var hits = new List<(int Line, string Rule)>();
        List<(int Index, string Name, bool IsHash)> declarations = Declarations(code);
        var names = declarations.Where(d => d.IsHash).Select(d => d.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (names.Count != 0)
        {
            string receiver = @"(?<![\w.])(?:this\s*\.\s*)?(?<recv>" + string.Join("|", names.Select(Regex.Escape)) + @")\b";
            var patterns = new (string Rule, Regex Pattern)[]
            {
                ("foreach over Dictionary/HashSet", new Regex(@"\bforeach\s*\([^;{}]*?\bin\s+" + receiver + @"\s*(?:\)|\.\s*(?:Keys|Values)\b)")),
                ("Dictionary .Keys/.Values", new Regex(receiver + @"\s*\.\s*(?:Keys|Values)\b")),
                ("order-sensitive LINQ over Dictionary/HashSet", new Regex(receiver + @"\s*\.\s*(?:" + OrderSensitiveLinq + @")\s*[(<]")),
            };
            foreach (var (rule, pattern) in patterns)
            {
                foreach (Match m in pattern.Matches(code))
                {
                    Group recv = m.Groups["recv"];
                    int end = m.Value.EndsWith(")", StringComparison.Ordinal) && rule.StartsWith("foreach", StringComparison.Ordinal) ? m.Index + m.Length - 1 : m.Index + m.Length;
                    if (m.Value.EndsWith("(", StringComparison.Ordinal) || m.Value.EndsWith("<", StringComparison.Ordinal))
                    {
                        // LINQ step: the chain continues after this call's argument list.
                        int open = m.Index + m.Length - 1;
                        end = SkipBalanced(code, open);
                    }

                    if (IsHashAt(declarations, recv.Value, recv.Index) && !IsReordered(code, recv.Index, end))
                    {
                        hits.Add((LineOf(code, m.Index), rule));
                    }
                }
            }
        }

        foreach (Match m in RandomisedHash.Matches(code))
        {
            hits.Add((LineOf(code, m.Index), "process-randomised hash (GetHashCode / System.HashCode)"));
        }

        foreach (Match m in SortCall.Matches(code))
        {
            string op = m.Groups["op"].Value;
            bool isArraySort = m.Value.StartsWith("Array", StringComparison.Ordinal);
            int args = TopLevelArgumentCount(code, m.Index + m.Length);
            bool missingComparer = op == "Sort" ? (isArraySort ? args == 1 : args == 0) : args == 1;
            if (missingComparer)
            {
                hits.Add((LineOf(code, m.Index), op + " without an explicit comparer"));
            }
        }

        return hits.Distinct().OrderBy(h => h.Line).ThenBy(h => h.Rule, StringComparer.Ordinal).ToList();
    }

    /// <summary>Index just after the bracket group (generic '&lt;…&gt;' then call '(…)') that starts at <paramref name="open"/>.</summary>
    private static int SkipBalanced(string code, int open)
    {
        int j = open;
        if (code[j] == '<')
        {
            int angle = 0;
            while (j < code.Length)
            {
                angle += code[j] == '<' ? 1 : code[j] == '>' ? -1 : 0;
                j++;
                if (angle == 0)
                {
                    break;
                }
            }

            while (j < code.Length && char.IsWhiteSpace(code[j]))
            {
                j++;
            }
        }

        if (j < code.Length && code[j] == '(')
        {
            int depth = 0;
            while (j < code.Length)
            {
                depth += code[j] == '(' ? 1 : code[j] == ')' ? -1 : 0;
                j++;
                if (depth == 0)
                {
                    break;
                }
            }
        }

        return j;
    }

    /// <summary>
    /// Number of top-level arguments of a call whose '(' ends just before <paramref name="start"/>.
    /// Angle brackets are not tracked (they are ambiguous with comparisons); generic arguments with
    /// commas inside a sort call are rare enough to accept the miscount.
    /// </summary>
    private static int TopLevelArgumentCount(string code, int start)
    {
        int depth = 0;
        int commas = 0;
        bool any = false;
        for (int i = start; i < code.Length; i++)
        {
            char c = code[i];
            if (c == '(' || c == '[' || c == '{')
            {
                depth++;
            }
            else if (c == ')' || c == ']' || c == '}')
            {
                if (c == ')' && depth == 0)
                {
                    return any ? commas + 1 : 0;
                }

                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                commas++;
            }

            if (!char.IsWhiteSpace(c))
            {
                any = true;
            }
        }

        return any ? commas + 1 : 0;
    }

    private static int LineOf(string code, int index)
    {
        int line = 1;
        for (int i = 0; i < index; i++)
        {
            if (code[i] == '\n')
            {
                line++;
            }
        }

        return line;
    }

    [Fact]
    public void SimCoreHasNoUnorderedEnumerationOrComparerlessSort()
    {
        string src = Path.Combine(RepoRoot(), "src");
        var hits = new List<string>();
        int scanned = 0;
        foreach (string project in SimCoreProjects)
        {
            var files = Directory.GetFiles(Path.Combine(src, project), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                .OrderBy(f => f, StringComparer.Ordinal);
            foreach (string file in files)
            {
                scanned++;
                string code = StripCommentsAndStrings(File.ReadAllText(file));
                string[] lines = code.Split('\n');
                foreach (var (line, rule) in OrderingHits(code))
                {
                    hits.Add(Path.GetRelativePath(src, file) + ":" + line + " [" + rule + "] " + lines[line - 1].Trim());
                }
            }
        }

        Assert.True(scanned > 10, "too few files scanned");
        Assert.True(hits.Count == 0, "Unordered enumeration / comparer-less sort in MK.Core or MK.Sim (07 §4.4 rules 4 and 6):\n" + string.Join("\n", hits));
    }

    [Theory]
    [InlineData("var d = new Dictionary<string, int>(); foreach (var kv in d) { }", true)]
    [InlineData("private readonly Dictionary<string, List<int>> _map = new(); void F() { foreach (string k in _map.Keys) { } }", true)]
    [InlineData("IReadOnlyDictionary<int, Fx> table; void F() { var v = table.Values; }", true)]
    [InlineData("HashSet<CountyId> seen = new HashSet<CountyId>(); var l = seen.ToList();", true)]
    [InlineData("void F(Dictionary<string, string> args) { foreach (var a in this.args) { } }", true)]
    [InlineData("var d = new Dictionary<string, int>(); if (d.TryGetValue(\"a\", out int v)) { } d[\"b\"] = 1;", false)]
    [InlineData("var d = new Dictionary<string, int>(); bool any = d.ContainsKey(k); int n = d.Count;", false)]
    [InlineData("var list = new List<int>(); foreach (int x in list) { }", false)]
    [InlineData("SortedDictionary<int, int> s; foreach (var kv in s) { }", false)]
    [InlineData("var d = new Dictionary<string, int>(); foreach (var x in dx) { }", false)]
    [InlineData("void A() { var args = new List<int>(); foreach (int a in args) { } } void B() { var args = new Dictionary<string, string>(); args[k] = v; }", false)]
    [InlineData("void A() { var args = new Dictionary<string, string>(); } void B(List<int> args) { foreach (int a in args) { } }", false)]
    [InlineData("void A() { var args = new List<int>(); } void B() { var args = new HashSet<int>(); foreach (int a in args) { } }", true)]
    [InlineData("foreach (var kv in _byId) { } private readonly Dictionary<string, X> _byId = new();", true)]
    [InlineData("_today.Sort();", true)]
    [InlineData("_today.Sort(Command.CompareOrder);", false)]
    [InlineData("list.Sort((a, b) => a.Id.CompareTo(b.Id));", false)]
    [InlineData("Array.Sort(keys);", true)]
    [InlineData("Array.Sort(keys, StringComparer.Ordinal);", false)]
    [InlineData("var o = xs.OrderBy(x => x.Name);", true)]
    [InlineData("var o = xs.OrderBy(x => x.Name, StringComparer.Ordinal);", false)]
    [InlineData("var o = xs.OrderBy(x => Key(x, y), Cmp).ThenBy(x => x.Id);", true)]
    [InlineData("var o = xs.OrderBy(x => x.A > 0 ? 1 : 0, Comparer<int>.Default);", false)]
    [InlineData("var d = new Dictionary<string, int>(); foreach (string k in d.Keys.OrderBy(k => k, StringComparer.Ordinal)) { }", false)]
    [InlineData("var d = new Dictionary<string, int>(); var l = d.Values.Where(v => v > 0).OrderBy(v => v, Comparer<int>.Default).ToList();", false)]
    [InlineData("var d = new Dictionary<string, int>(); var l = d.Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();", false)]
    [InlineData("var d = new Dictionary<string, int>(); var s = new SortedSet<string>(d.Keys, StringComparer.Ordinal);", false)]
    [InlineData("var d = new Dictionary<string, int>(); var l = d.Keys.Where(k => k.Length > 0).ToList();", true)]
    [InlineData("var d = new Dictionary<string, int>(); var l = d.Keys.OrderBy(k => k).ToList();", true)]
    [InlineData("var d = new Dictionary<string, int>(); foreach (var kv in d) { } var o = xs.OrderBy(x => x, Cmp);", true)]
    [InlineData("int h = name.GetHashCode();", true)]
    [InlineData("int h = HashCode.Combine(a, b);", true)]
    [InlineData("public override int GetHashCode() => unchecked((Index * 397) ^ Generation);", false)]
    public void OrderingScanner_SelfTest(string code, bool expectHit)
    {
        Assert.Equal(expectHit, OrderingHits(StripCommentsAndStrings(code)).Count != 0);
    }

    [Fact]
    public void SourceHasNoForbiddenApis()
    {
        string src = Path.Combine(RepoRoot(), "src");
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(files);

        var hits = new List<string>();
        foreach (string file in files)
        {
            string[] lines = StripCommentsAndStrings(File.ReadAllText(file)).Split('\n');
            for (int ln = 0; ln < lines.Length; ln++)
            {
                foreach (var (rule, pattern) in Forbidden)
                {
                    if (pattern.IsMatch(lines[ln]))
                    {
                        hits.Add(Path.GetRelativePath(src, file) + ":" + (ln + 1) + " [" + rule + "] " + lines[ln].Trim());
                    }
                }
            }
        }

        Assert.True(hits.Count == 0, "Forbidden APIs in src:\n" + string.Join("\n", hits));
    }

    [Theory]
    [InlineData("double x = 1;", true)]
    [InlineData("// double x = 1;", false)]
    [InlineData("var s = \"double\";", false)]
    [InlineData("var s = @\"a \"\" float\";", false)]
    [InlineData("/* float */ int x;", false)]
    [InlineData("var r = new Random(1);", true)]
    [InlineData("var t = DateTime.Now;", true)]
    [InlineData("using UnityEngine;", true)]
    [InlineData("var k = EdtfKind.Single;", false)]
    [InlineData("var r = Math.Sqrt(2);", true)]
    [InlineData("char c = '\"'; float f;", true)]
    public void Scanner_SelfTest(string code, bool expectHit)
    {
        string stripped = StripCommentsAndStrings(code);
        bool hit = Forbidden.Any(f => f.Pattern.IsMatch(stripped));
        Assert.Equal(expectHit, hit);
    }
}

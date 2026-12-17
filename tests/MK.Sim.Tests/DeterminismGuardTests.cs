using System.Text;
using System.Text.RegularExpressions;

namespace MK.Sim.Tests;

/// <summary>
/// Source scan standing in for the LOC001/LOC003-style Roslyn analyzers until they exist (08 SIM-08):
/// forbidden APIs must not appear in code under src/ (comments and string literals are ignored).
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

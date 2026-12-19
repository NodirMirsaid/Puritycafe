using System.Text.Json;
using System.Xml.Linq;

namespace MK.Sim.Tests;

/// <summary>
/// Keeps the Unity assembly definitions next to src/*/*.csproj in sync with the dotnet projects (unity/README.md):
/// one asmdef per library, named like the assembly, engine references off, project references mirrored and
/// NuGet packages declared as precompiled references.
/// </summary>
public class UnityAsmdefTests
{
    public static IEnumerable<object[]> Projects()
        => Directory.GetFiles(Path.Combine(TestPaths.RepoRoot, "src"), "*.csproj", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => new object[] { Path.GetFileNameWithoutExtension(p) });

    [Theory]
    [MemberData(nameof(Projects))]
    public void Asmdef_MatchesCsproj(string name)
    {
        string dir = Path.Combine(TestPaths.RepoRoot, "src", name);
        string asmdefPath = Path.Combine(dir, name + ".asmdef");
        Assert.True(File.Exists(asmdefPath), "missing " + asmdefPath);

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(asmdefPath));
        JsonElement root = json.RootElement;
        Assert.Equal(name, root.GetProperty("name").GetString());
        Assert.True(root.GetProperty("noEngineReferences").GetBoolean(), name + ": noEngineReferences must be true");
        Assert.False(root.GetProperty("allowUnsafeCode").GetBoolean());

        XDocument csproj = XDocument.Load(Path.Combine(dir, name + ".csproj"));
        var projectRefs = csproj.Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value))
            .OrderBy(s => s, StringComparer.Ordinal).ToList();
        var asmdefRefs = root.GetProperty("references").EnumerateArray().Select(e => e.GetString()!)
            .OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(projectRefs, asmdefRefs);

        // Direct or transitive NuGet dependencies must be available to Unity as precompiled DLLs.
        var packages = csproj.Descendants("PackageReference").Select(e => e.Attribute("Include")!.Value).ToList();
        if (projectRefs.Contains("MK.Content"))
        {
            packages.Add("YamlDotNet");
        }

        var precompiled = root.GetProperty("precompiledReferences").EnumerateArray().Select(e => e.GetString()!).ToList();
        foreach (string p in packages.Distinct())
        {
            Assert.Contains(p + ".dll", precompiled);
        }

        Assert.Equal(precompiled.Count > 0, root.GetProperty("overrideReferences").GetBoolean());
    }

    [Fact]
    public void UnityShell_ReferencesSrcPackage()
    {
        using JsonDocument pkg = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "src", "package.json")));
        string name = pkg.RootElement.GetProperty("name").GetString()!;
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.RepoRoot, "unity", "Packages", "manifest.json")));
        Assert.Equal("file:../../src", manifest.RootElement.GetProperty("dependencies").GetProperty(name).GetString());
    }
}

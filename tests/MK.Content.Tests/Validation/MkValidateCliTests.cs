using MK.Content.Validation;
using MK.Tools.Validate;

namespace MK.Content.Tests.Validation;

/// <summary>The mk-validate command line (exit codes) and the loader/validator hand-over.</summary>
public class MkValidateCliTests
{
    private const string GeneratedCharacter = """
        - id: ch.nobody
          names: { ru: "Никто" }
          sex: m
          birth: "0840"
          culture: anglo_saxon
          faith: chr_united
          start_states: { "867": { alive: true } }
          category: generated
          review: { state: draft }
        """;

    private static int Run(params string[] args)
    {
        TextWriter stdout = Console.Out;
        TextWriter stderr = Console.Error;
        try
        {
            Console.SetOut(TextWriter.Null);
            Console.SetError(TextWriter.Null);
            return Program.Main(args);
        }
        finally
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
        }
    }

    [Fact]
    public void Bi867_ExitsWithZero()
    {
        Assert.Equal(0, Run(TestPaths.ContentRoot, "--pack", "bi-867"));
        Assert.Equal(0, Run(TestPaths.ContentRoot, "--pack", "bi-867", "--errors-only", "--rule", "VAL-C18"));
    }

    [Fact]
    public void StrictMode_RejectsAiDrafts()
    {
        Assert.Equal(1, Run(TestPaths.ContentRoot, "--pack", "bi-867", "--strict"));
    }

    [Fact]
    public void BlockingError_ExitsWithOne()
    {
        using var content = new TempContent();
        content.Write("pack/characters.yaml", GeneratedCharacter);
        Assert.Equal(1, Run(content.Root, "--pack", "pack"));
    }

    [Fact]
    public void UsageErrors_ExitWithTwo()
    {
        Assert.Equal(2, Run());
        Assert.Equal(2, Run(TestPaths.ContentRoot));
        Assert.Equal(2, Run(TestPaths.ContentRoot, "--pack"));
        Assert.Equal(2, Run(TestPaths.ContentRoot, "--pack", "bi-867", "--bogus"));
        Assert.Equal(2, Run(Path.Combine(TestPaths.ContentRoot, "no-such-dir"), "--pack", "bi-867"));
        Assert.Equal(0, Run("--list-rules"));
        Assert.Equal(0, Run("--help"));
    }

    [Fact]
    public void LoaderCodesRecheckedByTheValidator_AreReportedOnce()
    {
        using var content = new TempContent();
        content.Write("pack/characters.yaml", GeneratedCharacter);
        ValidationReport report = HistoryValidator.Validate(content.Load());
        Assert.Single(report.WithCode("VAL-C18"));
        Assert.True(report.HasBlocking);
    }

    [Fact]
    public void UpdateIdSnapshot_WritesTheSnapshot()
    {
        using var content = new TempContent();
        content.Write("pack/characters.yaml", GeneratedCharacter);
        Run(content.Root, "--pack", "pack", "--update-id-snapshot");
        string path = Path.Combine(content.Root, "pack", ".ids-snapshot");
        Assert.True(File.Exists(path));
        string[] ids = File.ReadAllLines(path).Where(l => l.Length > 0 && l[0] != '#').ToArray();
        Assert.Equal(new[] { "ch.nobody" }, ids);
    }

    [Fact]
    public void UpdateIdSnapshot_IsRefusedWhileIdsAreMissing()
    {
        using var content = new TempContent();
        content.Write("pack/characters.yaml", GeneratedCharacter);
        const string Snapshot = "# old\ncty.gone\nch.nobody\n";
        content.Write("pack/.ids-snapshot", Snapshot);
        Assert.Equal(1, Run(content.Root, "--pack", "pack", "--update-id-snapshot", "--rule", "VAL-P01"));
        Assert.Equal(Snapshot, File.ReadAllText(Path.Combine(content.Root, "pack", ".ids-snapshot")));

        content.Write("pack/id_migrations.yaml", "- from: cty.gone\n  note_ru: \"Удалено: графство вне карты\"\n");
        Run(content.Root, "--pack", "pack", "--update-id-snapshot", "--rule", "VAL-P01"); // other blocking errors still exit 1
        Assert.DoesNotContain("cty.gone", File.ReadAllText(Path.Combine(content.Root, "pack", ".ids-snapshot")));
    }

    [Fact]
    public void UpdateIdSnapshot_IsRefused_EvenWhenTheRuleFilterSkipsValP01()
    {
        // Review s3/pipeline: the refusal used the filtered report, so --rule <other> froze the ID loss.
        using var content = new TempContent();
        content.Write("pack/characters.yaml", GeneratedCharacter);
        const string Snapshot = "# old\ncty.gone\nch.nobody\n";
        content.Write("pack/.ids-snapshot", Snapshot);
        Assert.Equal(1, Run(content.Root, "--pack", "pack", "--update-id-snapshot", "--rule", "VAL-C04"));
        Assert.Equal(Snapshot, File.ReadAllText(Path.Combine(content.Root, "pack", ".ids-snapshot")));
    }

    [Fact]
    public void Bi867_HasAnIdSnapshot_AndNoIdLoss()
    {
        Assert.True(File.Exists(Path.Combine(TestPaths.ContentRoot, "bi-867", ".ids-snapshot")));
        ValidationReport report = HistoryValidator.Validate(MK.Content.Loading.ContentLoader.Load(TestPaths.ContentRoot, "bi-867"));
        Assert.Empty(report.WithCode("VAL-P01"));
    }
}

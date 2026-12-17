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
}

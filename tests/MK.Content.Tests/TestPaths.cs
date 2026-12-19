namespace MK.Content.Tests;

internal static class TestPaths
{
    /// <summary>Repository root (directory containing MedievalKingdoms.sln).</summary>
    public static string RepoRoot
    {
        get
        {
            string? dir = AppContext.BaseDirectory;
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir, "MedievalKingdoms.sln")))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir);
            }

            throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
        }
    }

    public static string ContentRoot => Path.Combine(RepoRoot, "content");
}

/// <summary>A throw-away content root in the temp directory.</summary>
internal sealed class TempContent : IDisposable
{
    public const string MinimalSources = """
        - id: src.asc
          class: P1
          title_ru: "Англосаксонская хроника"
          bias_ru: "Для IX в. — круг двора Альфреда"
          review: { state: ai_draft }
        - id: src.asser
          class: P1
          title_ru: "Ассер, «Жизнь короля Альфреда»"
          bias_ru: "Придворный биограф"
          review: { state: ai_draft }
        """;

    public const string Manifest = """
        id: pack
        name_ru: "Тест"
        region: bi
        era: "867"
        start_date: "0867-01-01"
        review: { state: draft }
        """;

    public TempContent()
    {
        Root = Path.Combine(Path.GetTempPath(), "mk-content-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(Root, "pack"));
        Write("sources.yaml", MinimalSources);
        Write("pack/pack.yaml", Manifest);
    }

    public string Root { get; }

    public TempContent Write(string relativePath, string text)
    {
        string path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return this;
    }

    public Loading.LoadResult Load(Loading.LoadOptions? options = null) => Loading.ContentLoader.Load(Root, "pack", options);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

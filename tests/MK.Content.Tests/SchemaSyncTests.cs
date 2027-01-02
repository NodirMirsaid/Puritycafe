using System.Text.Json;
using MK.Content.Loading;

namespace MK.Content.Tests;

/// <summary>JSON Schemas in content/schema mirror the loader's closed field lists.</summary>
public class SchemaSyncTests
{
    public static IEnumerable<object[]> Schemas()
    {
        yield return new object[] { "source", ContentSchema.Source };
        yield return new object[] { "pack", ContentSchema.Pack };
        yield return new object[] { "character", ContentSchema.Character };
        yield return new object[] { "dynasty", ContentSchema.Dynasty };
        yield return new object[] { "house", ContentSchema.House };
        yield return new object[] { "title", ContentSchema.Title };
        yield return new object[] { "county", ContentSchema.County };
        yield return new object[] { "place", ContentSchema.Place };
        yield return new object[] { "assignment", ContentSchema.Assignment };
        yield return new object[] { "claim", ContentSchema.Claim };
        yield return new object[] { "birth_arrival", ContentSchema.BirthArrival };
        yield return new object[] { "name", ContentSchema.Name };
        yield return new object[] { "id_migration", ContentSchema.IdMigration };
        yield return new object[] { "adjacency", ContentSchema.Adjacency };
        yield return new object[] { "warband", ContentSchema.Warband };
        yield return new object[] { "holding", ContentSchema.HoldingSite };
        yield return new object[] { "event", ContentSchema.Event };
        yield return new object[] { "chapter", ContentSchema.Chapter };
    }

    private static JsonElement LoadSchema(string name)
    {
        string path = Path.Combine(TestPaths.ContentRoot, "schema", name + ".schema.json");
        Assert.True(File.Exists(path), "missing " + path);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void SchemaProperties_MatchLoaderFields(string name, IReadOnlyList<string> fields)
    {
        JsonElement schema = LoadSchema(name);
        JsonElement def = schema;
        if (schema.TryGetProperty("type", out JsonElement type) && type.GetString() == "array")
        {
            def = schema.GetProperty("items");
        }

        if (def.TryGetProperty("$ref", out JsonElement reference))
        {
            string key = reference.GetString()!.Split('/').Last();
            def = schema.GetProperty("$defs").GetProperty(key);
        }

        var properties = def.GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(fields.OrderBy(n => n, StringComparer.Ordinal).ToArray(), properties);
        Assert.False(def.GetProperty("additionalProperties").GetBoolean());
    }

    public static IEnumerable<object[]> Definitions()
    {
        yield return new object[] { "event", "option", ContentSchema.EventOption };
        yield return new object[] { "event", "actor", ContentSchema.EventActor };
        yield return new object[] { "chapter", "deed", ContentSchema.ChapterDeed };
        yield return new object[] { "personality", "trait", ContentSchema.Trait };
        yield return new object[] { "personality", "personality", ContentSchema.Personality };
    }

    /// <summary>Nested definitions (event options and actors, the trait catalogue and personalities of rp/history).</summary>
    [Theory]
    [MemberData(nameof(Definitions))]
    public void SchemaDefinitions_MatchLoaderFields(string name, string definition, IReadOnlyList<string> fields)
    {
        JsonElement def = LoadSchema(name).GetProperty("$defs").GetProperty(definition);
        var properties = def.GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(fields.OrderBy(n => n, StringComparer.Ordinal).ToArray(), properties);
        Assert.False(def.GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public void ReviewDefinition_MatchesLoaderFields()
    {
        JsonElement common = LoadSchema("common");
        var properties = common.GetProperty("$defs").GetProperty("review").GetProperty("properties").EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);
        Assert.Equal(ContentSchema.Review.OrderBy(n => n, StringComparer.Ordinal), properties);
    }

    [Fact]
    public void AllSchemaFiles_AreValidJson_WithIds()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(TestPaths.ContentRoot, "schema"), "*.json"))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
            Assert.Equal("https://json-schema.org/draft/2020-12/schema", doc.RootElement.GetProperty("$schema").GetString());
            Assert.True(doc.RootElement.TryGetProperty("$id", out _), file);
        }
    }
}

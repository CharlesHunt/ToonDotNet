using System.Text.Json;

namespace ToonFormat.Tests;

// Output that published versions really wrote (Fixtures/legacy-output, see its README),
// kept so that TOON_V4_4.md decision 2 is proven against real bytes. Every record holds at
// least one of the five shapes, which the decoder rejects by default and reads back to the
// input with DecodeOptions.AcceptLegacyToonDotNetFormats = true.
public class LegacyOutputCorpusTests
{
    private sealed record Saved(string Name, string[] Writers, int[] Shapes, JsonElement Input, string Toon);

    private static readonly Dictionary<string, Saved> Corpus = Load();

    private static Dictionary<string, Saved> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "legacy-output", "corpus.json");
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<Saved[]>(File.ReadAllText(path), options)!.ToDictionary(r => r.Name);
    }

    private static IEnumerable<object[]> Names(Func<Saved, bool> filter) =>
        Corpus.Values.Where(filter).Select(r => new object[] { r.Name });

    // Every record holds at least one of the five shapes, and the default decoder rejects all five.
    public static IEnumerable<object[]> NeedingTheOption => Names(_ => true);

    private static void DecodesToInput(Saved saved, DecodeOptions options) =>
        Assert.Equal(
            JsonSerializer.Serialize(saved.Input),
            JsonSerializer.Serialize(Toon.Decode(saved.Toon, options)));

    [Theory]
    [MemberData(nameof(NeedingTheOption))]
    public void Rejected_shapes_are_read_only_with_the_legacy_option(string name)
    {
        Saved saved = Corpus[name];
        foreach (bool strict in new[] { true, false })
        {
            Assert.Throws<InvalidOperationException>(() =>
                Toon.Decode(saved.Toon, new DecodeOptions { Strict = strict }));
            DecodesToInput(saved, new DecodeOptions { Strict = strict, AcceptLegacyToonDotNetFormats = true });
        }
    }


    // Records must not quietly disappear: the counts change only with the corpus README.
    [Theory]
    [InlineData(1, 75)]
    [InlineData(2, 60)]
    [InlineData(3, 32)]
    [InlineData(4, 64)]
    [InlineData(5, 35)]
    public void Corpus_keeps_its_records_for_each_shape(int shape, int count) =>
        Assert.Equal(count, Corpus.Values.Count(r => r.Shapes.Contains(shape)));

    // The versions the plan names as the writers of each shape.
    [Theory]
    [InlineData(1, "4.1.1.2")]
    [InlineData(2, "4.1.1.2")]
    [InlineData(3, "4.1.1.2")]
    [InlineData(4, "4.1.1.2")]
    [InlineData(5, "1.7.2")]
    [InlineData(5, "1.7.3")]
    public void Each_shape_has_output_from_the_version_that_wrote_it(int shape, string writer) =>
        Assert.Contains(Corpus.Values, r => r.Shapes.Contains(shape) && r.Writers.Contains(writer));
}

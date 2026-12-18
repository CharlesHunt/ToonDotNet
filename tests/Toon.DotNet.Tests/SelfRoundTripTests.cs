using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToonFormat.Tests;

// The library must be able to read what it writes. Two defects broke that:
//
//  - an empty object inside a list is written as a bare "-" (TOON_V4_4.md gap D1), but
//    the decoder accepted only "- " and threw: [{}] could not be read back;
//  - a table column name containing a double quote (gap B3) threw, because the search for
//    the field list's closing brace did not honour backslash escapes.
//
// The seeded random test at the bottom is how both were found. It is deterministic.
public class SelfRoundTripTests
{
    private static readonly EncodeOptions[] EncoderSettings =
    [
        new EncodeOptions(),
        new EncodeOptions { SpecVersion = ToonSpecVersion.V3 },
        new EncodeOptions { Delimiter = '\t' },
        new EncodeOptions { Delimiter = '|' },
    ];

    // Numbers are compared by value: keeping a number's exact text is a separate, known
    // gap (E2), and is not what these tests are about.
    private static string Canon(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", e.EnumerateObject().Select(p => JsonSerializer.Serialize(p.Name) + ":" + Canon(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", e.EnumerateArray().Select(Canon)) + "]",
        JsonValueKind.Number => e.GetDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        JsonValueKind.String => JsonSerializer.Serialize(e.GetString()),
        _ => e.GetRawText(),
    };

    private static string? RoundTripFailure(string json, EncodeOptions options, DecodeOptions? decode = null)
    {
        JsonElement input = JsonDocument.Parse(json).RootElement;
        string toon = Toon.Encode(input, options);
        try
        {
            // V3 keeps list-array items at the depth that released readers understand (decision 8),
            // which the default decoder rejects.
            decode ??= new DecodeOptions();
            if (options.SpecVersion == ToonSpecVersion.V3)
                decode.AcceptLegacyToonDotNetFormats = true;
            JsonElement actual = Toon.Decode(toon, decode);
            return Canon(input) == Canon(actual)
                ? null
                : $"data changed\ninput:  {json}\nencoded:\n{toon}\nread as: {Canon(actual)}";
        }
        catch (Exception e)
        {
            return $"decode threw {e.GetType().Name}: {e.Message.Split('\n')[0]}\ninput: {json}\nencoded:\n{toon}";
        }
    }

    private static void AssertRoundTrips(string json)
    {
        foreach (var options in EncoderSettings)
        {
            Assert.Null(RoundTripFailure(json, options));
            Assert.Null(RoundTripFailure(json, options, new DecodeOptions { Strict = false }));
        }
    }

    // ---- empty object as a list item ----

    [Theory]
    [InlineData("""[{}]""")]
    [InlineData("""[{},{}]""")]
    [InlineData("""{"a":[{},1]}""")]
    [InlineData("""{"a":[1,{},{"x":1},{}],"after":2}""")]
    [InlineData("""[[{}]]""")]
    [InlineData("""{"i":[{"p":[{}],"id":1},5]}""")]
    [InlineData("""{"i":[{"id":1,"p":[{},{}]},5]}""")]
    [InlineData("""{"a":[{},[],"",null]}""")]
    public void Empty_object_in_a_list(string json) => AssertRoundTrips(json);

    [Fact]
    public void Bare_hyphen_reads_as_an_empty_object()
    {
        Assert.Equal("""{"a":[{},1]}""", JsonSerializer.Serialize(Toon.Decode("a[2]:\n  -\n  - 1")));
        // A quoted or spaced hyphen is still text, not an empty object.
        Assert.Equal("""{"a":["-"]}""", JsonSerializer.Serialize(Toon.Decode("a[1]:\n  - \"-\"")));
        Assert.Equal("""{"a":["-"]}""", JsonSerializer.Serialize(Toon.Decode("a[1]: \"-\"")));
    }

    // A "-" with lines nested under it is not an empty object. It must stay an error, not
    // become a successful decode that has silently dropped those lines.
    [Theory]
    [InlineData("a[1]:\n  -\n    x: 1")]
    [InlineData("a[1]:\n  -\n      x: 1")]
    [InlineData("a[2]:\n  -\n    x: 1\n  - 2")]
    [InlineData("a[1]:\n  -\n    x: 1\nb: 2")]
    public void Bare_hyphen_with_nested_lines_is_still_rejected(string toon)
    {
        foreach (var strict in new[] { true, false })
            Assert.ThrowsAny<Exception>(() => Toon.Decode(toon, new DecodeOptions { Strict = strict }));
    }

    // ---- awkward column names in tables ----

    public static TheoryData<string> AwkwardNames => new()
    {
        "x\"y", "\"", "a\"}b", "a\"{b", "back\\slash", "end\\", "q\\\"z", "a}b", "a{b", "{c}",
        "a,b", "a|b", "a\tb", "a:b", "[n]", "a b",
    };

    [Theory]
    [MemberData(nameof(AwkwardNames))]
    public void Awkward_column_name(string name)
    {
        var n = JsonSerializer.Serialize(name);
        AssertRoundTrips("[{" + n + ":8}]");                                            // root table
        AssertRoundTrips("{\"r\":[{" + n + ":8,\"z\":1},{" + n + ":9,\"z\":2}]}");      // table under a key
        AssertRoundTrips("{\"i\":[{\"r\":[{" + n + ":8},{" + n + ":9}],\"id\":1},5]}"); // first field of a list item
        AssertRoundTrips("[{\"g\":{" + n + ":1,\"w\":2}}]");                            // inside a nested field group
        AssertRoundTrips("[{" + n + ":{\"w\":2},\"z\":3}]");                            // as a nested group's name
        AssertRoundTrips("{\"m\":{\"k1\":{" + n + ":1},\"k2\":{" + n + ":2}}}");        // keyed tabular form
    }

    // ---- seeded random documents ----

    private static readonly string[] Strings =
    [
        "", "x", "a b", " lead", "trail ", "-x", "- ", "-", "1", "05", "-1.5", "true", "null", "[1]: x", "[]",
        "{}", "a,b", "a|b", "a\tb", "a: b", "#c", "say \"q\"", "back\\slash", "line\nbreak", "é世", "[0]:", "k{v}", ":", "a\"}b",
    ];

    private static readonly string[] Keys =
    [
        "a", "b", "c", "id", "p", "rows", "a b", "1x", "a.b", "k:v", "-d", "[n]", "x\"y", "é", "{c}", "a,b", "a|b", "a}b", "back\\slash",
    ];

    private static JsonNode? Primitive(Random r) => r.Next(6) switch
    {
        0 => JsonValue.Create(r.Next(-50, 50)),
        1 => JsonValue.Create(r.Next(2) == 0),
        2 => null,
        3 => JsonValue.Create(Math.Round(r.NextDouble() * 100, 2)),
        _ => JsonValue.Create(Strings[r.Next(Strings.Length)]),
    };

    private static JsonNode? Generate(Random r, int depth)
    {
        int pick = depth >= 4 ? 0 : r.Next(10);
        if (pick <= 3)
            return Primitive(r);

        if (pick <= 6)
        {
            var obj = new JsonObject();
            for (int i = r.Next(4); i > 0; i--)
                obj[Keys[r.Next(Keys.Length)]] = Generate(r, depth + 1);
            return obj;
        }

        var array = new JsonArray();
        int length = r.Next(4);
        if (r.Next(3) == 0 && length > 0)
        {
            // Same keys in every item, so the table forms get exercised.
            var keys = Keys.OrderBy(_ => r.Next()).Take(1 + r.Next(3)).ToArray();
            for (int i = 0; i < length; i++)
            {
                var row = new JsonObject();
                foreach (var key in keys)
                    row[key] = Primitive(r);
                array.Add((JsonNode?)row);
            }
        }
        else
        {
            for (int i = 0; i < length; i++)
                array.Add(Generate(r, depth + 1));
        }

        return array;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_documents_read_back_unchanged(int setting)
    {
        var random = new Random(20261216);
        const int count = 5000;
        var failures = new List<(string Json, string Why)>();

        for (int i = 0; i < count; i++)
        {
            string json = Generate(random, 0)?.ToJsonString() ?? "null";
            var why = RoundTripFailure(json, EncoderSettings[setting]);
            if (why != null)
                failures.Add((json, why));
        }

        Assert.True(
            failures.Count == 0,
            $"{failures.Count} of {count} documents did not round-trip. Smallest:\n{failures.OrderBy(f => f.Json.Length).FirstOrDefault().Why}");
    }
}

using System.Text.Json;

namespace ToonFormat.Tests;

// Regression tests for a nested object used as the FIRST field of a list-item object
// (TOON_V4_4.md gap D2). The encoder writes the nested content two levels below the
// "- " line, as spec §10 requires:
//
//     - p:
//         x: 1        <- content of p (depth +2)
//       id: 2         <- sibling of p  (depth +1)
//
// but the decoder looked for the content one level below. A non-empty object threw, and
// an empty one silently swallowed the next field: [{"p":{},"id":2}] came back as
// [{"p":{"id":2}}]. Every published version writes these bytes, so only the decoder was
// wrong.
public class ListItemFirstFieldObjectRoundTripTests
{
    // Each is a complete JSON document that puts an object first inside a list item.
    public static TheoryData<string> Shapes => new()
    {
        """{"i":[{"p":{"x":1},"id":2},5]}""",
        """{"i":[{"p":{},"id":2},5]}""",
        """{"i":[{"p":{"x":1,"y":2}},5]}""",
        """{"i":[{"p":{}},5]}""",
        """[{"p":{},"id":2}]""",
        """[{"p":{"x":1},"id":2}]""",
        """{"i":[{"p":{"q":{"r":1}},"id":2},5]}""",
        """{"i":[{"p":{"q":{}},"id":2},5]}""",
        """{"i":[{"p":{"a":[1,2]},"id":2},5]}""",
        """{"i":[{"p":{"t":[{"k":1},{"k":2}]},"id":2},5]}""",
        """{"i":[{"p":{"l":[1,{"z":2}]},"id":2},5]}""",
        """{"i":[{"p":{"l":[{"q":{"z":1},"w":2},5]},"id":2},5]}""",
        """{"i":[{"p":{},"s":{"y":1}},5]}""",
        """{"i":[{"p":{"x":1},"s":{"y":1},"id":2},{"p":{},"id":3}]}""",
        """{"i":[{"p":{"x":1},"id":2},{"other":true}],"after":9}""",
    };

    private static void AssertRoundTrips(string json, EncodeOptions? encode = null, DecodeOptions? decode = null)
    {
        JsonElement input = JsonDocument.Parse(json).RootElement;
        string toon = Toon.Encode(input, encode);

        // V3 keeps list-array items one level shallower than the spec (decision 8), which needs the option.
        if (encode?.SpecVersion == ToonSpecVersion.V3)
        {
            decode ??= new DecodeOptions();
            decode.AcceptLegacyToonDotNetFormats = true;
        }

        JsonElement actual;
        try
        {
            actual = Toon.Decode(toon, decode);
        }
        catch (Exception e)
        {
            Assert.Fail($"Decode threw {e.GetType().Name}: {e.Message.Split('\n')[0]}\nencoded as:\n{toon}");
            return;
        }

        Assert.True(
            JsonSerializer.Serialize(input) == JsonSerializer.Serialize(actual),
            $"round trip changed the data\nencoded as:\n{toon}\nexpected: {JsonSerializer.Serialize(input)}\nactual:   {JsonSerializer.Serialize(actual)}");
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Default_options(string json) => AssertRoundTrips(json);

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Spec_V3_output(string json) =>
        AssertRoundTrips(json, new EncodeOptions { SpecVersion = ToonSpecVersion.V3 });

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Non_strict_decode(string json) => AssertRoundTrips(json, decode: new DecodeOptions { Strict = false });

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Indent_of_four(string json) =>
        AssertRoundTrips(json, new EncodeOptions { Indent = 4 }, new DecodeOptions { Indent = 4 });

    // Positions next to the defect that already worked and must keep working. A list-form
    // or tabular ARRAY as the first field has its own depth rule in this encoder, so the
    // fix must not touch it.
    [Theory]
    [InlineData("""{"i":[{"id":2,"p":{"x":1}},5]}""")]
    [InlineData("""{"i":[{"id":2,"p":{}},5]}""")]
    [InlineData("""{"i":[{"tags":[1,2],"id":7},5]}""")]
    [InlineData("""{"i":[{"tags":[{"a":1},5],"id":7},5]}""")]
    [InlineData("""{"i":[{"rows":[{"k":1},{"k":2}],"id":7},5]}""")]
    [InlineData("""{"i":[{"name":"x","id":7},5]}""")]
    [InlineData("""{"o":{"p":{"x":1},"id":2}}""")]
    public void Control_neighbouring_shapes(string json)
    {
        AssertRoundTrips(json);
        AssertRoundTrips(json, new EncodeOptions { SpecVersion = ToonSpecVersion.V3 });
    }

    // Reading direction, independent of this library's encoder: content two levels down
    // belongs to the object, a line one level down is its sibling.
    [Fact]
    public void Depth_decides_between_content_and_sibling()
    {
        Assert.Equal(
            """{"i":[{"p":{"x":1},"id":2}]}""",
            JsonSerializer.Serialize(Toon.Decode("i[1]:\n  - p:\n      x: 1\n    id: 2")));
        Assert.Equal(
            """{"i":[{"p":{},"id":2}]}""",
            JsonSerializer.Serialize(Toon.Decode("i[1]:\n  - p:\n    id: 2")));
    }
}

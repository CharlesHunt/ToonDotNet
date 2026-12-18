using System.Text.Json;

namespace ToonFormat.Tests;

// An array as the first field of a list-item object (TOON_V4_4.md phase 3, gaps D2 and G3; spec §10, §11):
// its items or rows stand at depth d+2, the object's next field at d+1, and the header declares the
// delimiter. The shallower depth that this library used to write is read only with
// AcceptLegacyToonDotNetFormats (decision 2, shapes 4 and 5), and ToonSpecVersion.V3 still writes it
// for list-form arrays (decision 8).
public class FirstFieldArrayTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };
    private static readonly DecodeOptions Legacy = new() { AcceptLegacyToonDotNetFormats = true };
    private static readonly DecodeOptions LegacyNonStrict = new() { Strict = false, AcceptLegacyToonDotNetFormats = true };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // ---- Decoding at d+2 -----------------------------------------------------------------

    [Theory]
    [InlineData("l[1]:\n  - a[2]:\n      - x\n      - y\n    b: 1", """{"l":[{"a":["x","y"],"b":1}]}""")]
    [InlineData("l[1]:\n  - a[2]:\n      - x\n      - y", """{"l":[{"a":["x","y"]}]}""")]
    [InlineData("l[1]:\n  - a[2]:\n      - id: 1\n        n: 2\n      - id: 3\n    b: 1", """{"l":[{"a":[{"id":1,"n":2},{"id":3}],"b":1}]}""")]
    [InlineData("items[1]:\n  - matrix[2]:\n      - [2]: 1,2\n      - [2]: 3,4\n    name: grid", """{"items":[{"matrix":[[1,2],[3,4]],"name":"grid"}]}""")]
    [InlineData("l[1]:\n  - a[2|]:\n      - x\n      - y\n    b: 1", """{"l":[{"a":["x","y"],"b":1}]}""")]
    [InlineData("l[2]:\n  - a[1]:\n      - x\n    b: 1\n  - a[1]:\n      - y\n    b: 2", """{"l":[{"a":["x"],"b":1},{"a":["y"],"b":2}]}""")]
    [InlineData("l[1]:\n  - a[0]:\n    b: 1", """{"l":[{"a":[],"b":1}]}""")]
    [InlineData("l[1]:\n  - \"\"[1]:\n      - x\n    b: 1", """{"l":[{"":["x"],"b":1}]}""")]
    public void A_first_field_list_array_has_its_items_at_depth_d_plus_2(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
        Assert.Equal(expected, Decoded(toon, Legacy));
        Assert.Equal(expected, Decoded(toon, LegacyNonStrict));
    }

    // The scope rules hold for it: the count is only checked, in strict mode.
    [Fact]
    public void A_first_field_list_array_is_a_scope()
    {
        const string toon = "l[1]:\n  - a[1]:\n      - x\n      - y\n    b: 1";
        Assert.Equal("""{"l":[{"a":["x","y"],"b":1}]}""", Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // ---- The shallow shapes, by default ----------------------------------------------------

    // Items at depth d+1 are not part of the array, so strict mode finds none and says so.
    [Theory]
    [InlineData("l[1]:\n  - a[2]:\n    - x\n    - y\n    b: 1")]
    [InlineData("l[1]:\n  - a[2]:\n    - x\n    - y")]
    [InlineData("l[1]:\n  - a[1]:\n    - id: 1\n    b: 2")]
    [InlineData("l[1]:\n  - a[1]:\n    - [2]: 1,2\n    b: 2")]
    [InlineData("l[1]:\n  - rows[2]{k,m}:\n    1,2\n    3,4\n    id: 7")]
    [InlineData("l[1]:\n  - rows[1]{k}:\n    1\n    id: 7")]
    public void Items_at_depth_d_plus_1_are_an_error_by_default(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    [Theory]
    [InlineData("l[1]:\n  - a[2]:\n    - x\n    - y\n    b: 1")]
    [InlineData("l[1]:\n  - rows[2]{k,m}:\n    1,2\n    3,4\n    id: 7")]
    // An item with a colon would otherwise be read as a field named "- id", handing back different data.
    [InlineData("l[1]:\n  - a[1]:\n    - id: 1\n    b: 2")]
    [InlineData("l[1]:\n  - a[1]:\n    - [2]: 1,2\n    b: 2")]
    [InlineData("l[1]:\n  - a[2|]:\n    - x: 1\n    - y: 2\n    b: 2")]
    public void Items_at_depth_d_plus_1_are_an_error_in_non_strict_mode_too(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // ---- The shallow shapes, with the legacy option (shapes 4 and 5) -------------------------

    [Theory]
    [InlineData("l[1]:\n  - a[2]:\n    - x\n    - y\n    b: 1", """{"l":[{"a":["x","y"],"b":1}]}""")]
    [InlineData("l[1]:\n  - a[2]:\n    - x\n    - y", """{"l":[{"a":["x","y"]}]}""")]
    [InlineData("l[1]:\n  - a[2]:\n    - id: 1\n    - id: 2\n    b: 2", """{"l":[{"a":[{"id":1},{"id":2}],"b":2}]}""")]
    [InlineData("l[1]:\n  - a[1]:\n    - [2]: 1,2\n    b: 2", """{"l":[{"a":[[1,2]],"b":2}]}""")]
    [InlineData("l[1]:\n  - a[2|]:\n    - x\n    - y\n    b: 1", """{"l":[{"a":["x","y"],"b":1}]}""")]
    [InlineData("l[2]:\n  - a[1]:\n    - x\n    b: 1\n  - 5", """{"l":[{"a":["x"],"b":1},5]}""")]
    [InlineData("l[1]:\n  - rows[2]{k,m}:\n    1,2\n    3,4\n    id: 7", """{"l":[{"rows":[{"k":1,"m":2},{"k":3,"m":4}],"id":7}]}""")]
    [InlineData("l[1]:\n  - rows[2|]{k|m}:\n    1|2\n    3|4\n    id: 7", """{"l":[{"rows":[{"k":1,"m":2},{"k":3,"m":4}],"id":7}]}""")]
    [InlineData("l[1]:\n  - rows[1]{k}:\n    1", """{"l":[{"rows":[{"k":1}]}]}""")]
    [InlineData("l[1]:\n  - rows[1|]{k}:\n    1\n    more[1|]{z}:\n      2", """{"l":[{"rows":[{"k":1}],"more":[{"z":2}]}]}""")]
    [InlineData("l[1]:\n  - a[1|]:\n    - x\n    more[1|]: y", """{"l":[{"a":["x"],"more":["y"]}]}""")]
    [InlineData("l[2]:\n  - rows[1]{k}:\n    1\n    id: 2\n  - 5", """{"l":[{"rows":[{"k":1}],"id":2},5]}""")]
    public void The_legacy_option_reads_items_and_rows_at_depth_d_plus_1(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, Legacy));
        Assert.Equal(expected, Decoded(toon, LegacyNonStrict));
    }

    // The option only turns errors into results: content at d+2 is always the spec's reading.
    [Fact]
    public void The_option_never_overrides_content_at_depth_d_plus_2()
    {
        const string toon = "l[1]:\n  - a[1]:\n      - x\n    - y: 1";
        Assert.Equal(Decoded(toon, NonStrict), Decoded(toon, LegacyNonStrict));
        Assert.Equal("""{"l":[{"a":["x"],"- y":1}]}""", Decoded(toon, LegacyNonStrict));
    }

    // A count of zero declares no items, so there is nothing to read at the shallower depth.
    [Fact]
    public void An_empty_first_field_array_does_not_take_the_shallow_items()
    {
        const string toon = "l[1]:\n  - a[0]:\n    - x";
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, Legacy));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, LegacyNonStrict));
    }

    // ---- Encoding ----------------------------------------------------------------------------

    private static string Encoded(string json, EncodeOptions options)
    {
        using var source = JsonDocument.Parse(json);
        return Toon.Encode(source.RootElement, options);
    }

    [Fact]
    public void V4_writes_first_field_list_items_at_depth_d_plus_2()
    {
        Assert.Equal("l[2]:\n  - a[2]:\n      - 1\n      - [1]: 2\n    b: 1\n  - b: 2",
            Encoded("""{"l":[{"a":[1,[2]],"b":1},{"b":2}]}""", new EncodeOptions()));
        Assert.Equal("l[2]:\n  - a[2]:\n      - id: 1\n      - id: 2\n        n: 3\n    b: 1\n  - b: 2",
            Encoded("""{"l":[{"a":[{"id":1},{"id":2,"n":3}],"b":1},{"b":2}]}""", new EncodeOptions()));
    }

    [Theory]
    [InlineData(',', "a[2]:")]
    [InlineData('\t', "a[2\t]:")]
    [InlineData('|', "a[2|]:")]
    public void The_first_field_header_declares_the_delimiter_under_V4_and_V3(char delimiter, string header)
    {
        foreach (var version in new[] { ToonSpecVersion.V4, ToonSpecVersion.V3 })
        {
            Assert.Contains("- " + header, Encoded("""[{"a":[{"id":1},{"id":2,"n":3}],"b":1},{"b":2}]""",
                new EncodeOptions { Delimiter = delimiter, SpecVersion = version }));
            Assert.Contains("- " + header, Encoded("""[{"a":[[1],[2]],"b":1},{"b":2}]""",
                new EncodeOptions { Delimiter = delimiter, SpecVersion = version }));
            Assert.Contains("- \"\"" + header.Substring(1), Encoded("""[{"":[[1],[2]],"b":1},{"b":2}]""",
                new EncodeOptions { Delimiter = delimiter, SpecVersion = version }));
        }
    }

    // V3 keeps the depth that released readers understand (decision 8).
    [Fact]
    public void V3_keeps_first_field_list_items_at_depth_d_plus_1()
    {
        Assert.Equal("l[2]:\n  - a[2]:\n    - id: 1\n    - id: 2\n      n: 3\n    b: 1\n  - b: 2",
            Encoded("""{"l":[{"a":[{"id":1},{"id":2,"n":3}],"b":1},{"b":2}]}""", new EncodeOptions { SpecVersion = ToonSpecVersion.V3 }));
    }

    [Theory]
    [InlineData("""[{"a":[{"id":1},{"id":2,"n":3}],"b":1},{"b":2}]""")]
    [InlineData("""[{"a":[[1],[2,3]],"b":1}]""")]
    [InlineData("""[{"a":[[{"x":1}],[{"x":2}]],"b":1},{"b":2}]""")]
    [InlineData("""[{"a":[{"p":[{"q":1},{"r":2}]},{"p":3}],"b":1}]""")]
    [InlineData("""[{"":[[1],[2]],"b":1}]""")]
    [InlineData("""[{"a b":[{"x":"p,q"},{"x":"r|s","y":"t\tu"}],"b":1}]""")]
    [InlineData("""{"l":[{"a":[{"id":1},{"id":2,"n":3}]},{"a":[[1],[2]],"c":1}]}""")]
    [InlineData("""[[{"a":[[1],[2]],"b":1}]]""")]
    [InlineData("""[{"a":[{"id":1},{"id":2,"n":3}],"t":[{"x":1},{"x":2}],"b":{"k":{"v":1},"j":{"v":2}}}]""")]
    public void First_field_arrays_round_trip_in_every_mode(string json)
    {
        using var source = JsonDocument.Parse(json);
        string expected = JsonSerializer.Serialize(source.RootElement);
        foreach (var version in new[] { ToonSpecVersion.V4, ToonSpecVersion.V3 })
        foreach (char delimiter in new[] { ',', '\t', '|' })
        {
            string toon = Toon.Encode(source.RootElement, new EncodeOptions { SpecVersion = version, Delimiter = delimiter });

            // V4 output is the spec's form and needs no option. V3 keeps comma field lists under
            // tab and pipe, and list-array items at depth d+1 (decision 8).
            var options = version == ToonSpecVersion.V3
                ? new DecodeOptions { AcceptLegacyToonDotNetFormats = true }
                : new DecodeOptions();
            Assert.Equal(expected, Decoded(toon, options));
            options.Strict = false;
            Assert.Equal(expected, Decoded(toon, options));
        }
    }
}

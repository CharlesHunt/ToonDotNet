using System.Text.Json;

namespace ToonFormat.Tests;

// The first field of a list-item object (TOON_V4_4.md phase 3, gaps C5 and D3; spec §10, §14.3):
// duplicate keys are an error in strict mode here as everywhere, and a keyed table may be the
// first field, written on the hyphen line with its entry rows at depth d+2.
public class ListItemObjectTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Spec §14.3: two sibling fields with the same key are an error in strict mode, whether the
    // first sits on the hyphen line or not, and whatever shape either of them has.
    [Theory]
    [InlineData("l[1]:\n  - id: 1\n    id: 2")]
    [InlineData("l[1]:\n  - id: 1\n    b: 0\n    id: 2")]
    [InlineData("l[1]:\n  - t[1]{a}:\n      1\n    t[1]: 2")]
    [InlineData("l[1]:\n  - a: 1\n    a[1]: 2")]
    [InlineData("l[1]:\n  - o:\n      x: 1\n    o: 2")]
    [InlineData("l[1]:\n  - a[1]: 1\n    a: 2")]
    [InlineData("l[1]:\n  - m[2:]{v}:\n      a: 1\n      b: 2\n    m: 3")]
    [InlineData("l[1]:\n  - x: 1\n    y: 2\n    y: 3")]
    public void A_repeated_key_in_a_list_item_object_is_an_error_in_strict_mode(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    [Theory]
    [InlineData("l[1]:\n  - id: 1\n    id: 2", """{"l":[{"id":2}]}""")]
    [InlineData("l[1]:\n  - t[1]{a}:\n      1\n    t[1]: 2", """{"l":[{"t":[2]}]}""")]
    [InlineData("l[1]:\n  - x: 1\n    y: 2\n    y: 3", """{"l":[{"x":1,"y":3}]}""")]
    public void A_repeated_key_in_a_list_item_object_is_last_write_wins_in_non_strict_mode(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // The same key in different objects is not a repeat.
    [Fact]
    public void The_same_key_in_different_list_items_is_fine()
    {
        Assert.Equal("""{"l":[{"id":1,"b":2},{"id":3,"b":4}]}""",
            Decoded("l[2]:\n  - id: 1\n    b: 2\n  - id: 3\n    b: 4", new DecodeOptions()));
    }

    // Spec §10: a keyed header on the hyphen line; entry rows at d+2, the next field at d+1.
    [Theory]
    [InlineData("l[1]:\n  - c[2:]{x}:\n      a: 1\n      b: 2\n    s: ok", """{"l":[{"c":{"a":{"x":1},"b":{"x":2}},"s":"ok"}]}""")]
    [InlineData("l[1]:\n  - c[2:]{x}:\n      a: 1\n      b: 2", """{"l":[{"c":{"a":{"x":1},"b":{"x":2}}}]}""")]
    [InlineData("l[2]:\n  - c[2:]{x,y}:\n      a: 1,2\n      b: 3,4\n    s: ok\n  - s: down", """{"l":[{"c":{"a":{"x":1,"y":2},"b":{"x":3,"y":4}},"s":"ok"},{"s":"down"}]}""")]
    [InlineData("l[1]:\n  - c[2:|]{x|y}:\n      a: 1|2\n      b: 3|4\n    s: ok", """{"l":[{"c":{"a":{"x":1,"y":2},"b":{"x":3,"y":4}},"s":"ok"}]}""")]
    [InlineData("l[1]:\n  - c[1:]{x,n{p,q}}:\n      a: 1,2,3\n    s: ok", """{"l":[{"c":{"a":{"x":1,"n":{"p":2,"q":3}}},"s":"ok"}]}""")]
    [InlineData("l[1]:\n  - c[0:]{x}:\n    s: ok", """{"l":[{"c":{},"s":"ok"}]}""")]
    [InlineData("l[1]:\n  - \"\"[2:]{x}:\n      a: 1\n      b: 2", """{"l":[{"":{"a":{"x":1},"b":{"x":2}}}]}""")]
    public void A_keyed_table_is_read_as_the_first_field_of_a_list_item_object(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // The scope rules hold here too: every entry is read in non-strict mode, the count is checked
    // in strict mode, and rows at d+1 are fields of the object, not entries.
    [Fact]
    public void A_keyed_first_field_obeys_the_scope_rules()
    {
        const string count = "l[1]:\n  - c[1:]{x}:\n      a: 1\n      b: 2\n    s: ok";
        Assert.Equal("""{"l":[{"c":{"a":{"x":1},"b":{"x":2}},"s":"ok"}]}""", Decoded(count, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(count));

        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode("l[1]:\n  - c[1:]{x,y}:\n      a: 1\n    s: ok", NonStrict));      // width
        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode("l[1]:\n  - c[1:]{x}:\n      boom\n    s: ok", NonStrict));         // no colon
        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode("l[1]:\n  - c[2:]{x}:\n    a: 1\n    b: 2"));                       // d+1 rows are fields
    }

    // Encoder: an object with at least two uniform entries, as the first field, is a keyed table
    // on the hyphen line (§9.5, §10). Later fields keep the nested key form of §8.
    [Fact]
    public void A_uniform_object_as_the_first_field_is_written_as_a_keyed_table_on_the_hyphen_line()
    {
        using var source = JsonDocument.Parse("""{"items":[{"config":{"a":{"x":1},"b":{"x":2}},"status":"ok"},{"status":"down"}]}""");
        Assert.Equal("items[2]:\n  - config[2:]{x}:\n      a: 1\n      b: 2\n    status: ok\n  - status: down",
            Toon.Encode(source.RootElement));
    }

    [Theory]
    [InlineData(',', "c[2:]{x,y}:", "a: 1,2")]
    [InlineData('\t', "c[2:\t]{x\ty}:", "a: 1\t2")]
    [InlineData('|', "c[2:|]{x|y}:", "a: 1|2")]
    public void The_keyed_header_on_the_hyphen_line_declares_the_delimiter(char delimiter, string header, string row)
    {
        using var source = JsonDocument.Parse("""[{"c":{"a":{"x":1,"y":2},"b":{"x":3,"y":4}},"s":1},{"t":2}]""");
        string toon = Toon.Encode(source.RootElement, new EncodeOptions { Delimiter = delimiter });
        Assert.Contains("- " + header, toon);
        Assert.Contains("      " + row, toon);
    }

    // V3 has no keyed form (decision 8), so its first field stays nested.
    [Fact]
    public void V3_keeps_the_nested_form()
    {
        using var source = JsonDocument.Parse("""[{"c":{"a":{"x":1},"b":{"x":2}},"s":1},{"t":2}]""");
        string toon = Toon.Encode(source.RootElement, new EncodeOptions { SpecVersion = ToonSpecVersion.V3 });
        Assert.DoesNotContain("[2:]", toon);
        Assert.Equal("""[{"c":{"a":{"x":1},"b":{"x":2}},"s":1},{"t":2}]""", JsonSerializer.Serialize(Toon.Decode(toon)));
    }

    // Everything the encoder can put on a hyphen line must read back, in both modes.
    [Theory]
    [InlineData("""[{"c":{"a":{"x":1},"b":{"x":2}},"s":"ok"},{"s":"down"}]""")]
    [InlineData("""[{"c":{"a":{"x":1},"b":{"x":2}}}]""")]
    [InlineData("""[{"":{"a":{"x":1},"b":{"x":2}},"s":1}]""")]
    [InlineData("""[{"c":{"a":{"x":1,"n":{"p":2}},"b":{"x":3,"n":{"p":4}}},"s":1}]""")]
    [InlineData("""[{"c":{"a b":{"x":"1,2"},"c:d":{"x":"p|q"}},"s":"t\tu"}]""")]
    [InlineData("""{"l":[{"c":{"a":{"x":1},"b":{"x":2}},"z":{"k":{"v":1},"j":{"v":2}}}]}""")]
    [InlineData("""[[{"c":{"a":{"x":1},"b":{"x":2}},"s":1}]]""")]
    [InlineData("""[{"c":{"a":{"x":null},"b":{"x":true}},"s":[1,2]}]""")]
    public void A_keyed_first_field_round_trips_in_every_delimiter(string json)
    {
        using var source = JsonDocument.Parse(json);
        // Serialized from the parsed source, so the comparison keeps every space inside keys and values.
        string expected = JsonSerializer.Serialize(source.RootElement);
        foreach (char delimiter in new[] { ',', '\t', '|' })
        {
            string toon = Toon.Encode(source.RootElement, new EncodeOptions { Delimiter = delimiter });
            Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
            Assert.Equal(expected, Decoded(toon, NonStrict));
        }
    }
}

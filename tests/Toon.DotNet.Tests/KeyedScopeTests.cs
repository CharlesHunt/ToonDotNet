using System.Text.Json;

namespace ToonFormat.Tests;

// A keyed tabular object is a scope, not a count (TOON_V4_4.md phase 3, gaps C1 and C2; spec §9.5):
// every entry row is read whatever N says, each row is as wide as the field list in both modes,
// and a line at entry depth without an unquoted colon is an error in both modes.
public class KeyedScopeTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Spec §14.4 (1): a declared count never truncates the entries, and N = 0 is no exception.
    [Theory]
    [InlineData("m[0:]{v}:\n  a: 1", """{"m":{"a":{"v":1}}}""")]
    [InlineData("m[0:]{v}:\n  a: 1\n  b: 2\nz: 9", """{"m":{"a":{"v":1},"b":{"v":2}},"z":9}""")]
    [InlineData("m[1:]{v}:\n  a: 1\n  b: 2", """{"m":{"a":{"v":1},"b":{"v":2}}}""")]
    [InlineData("[0:]{v}:\n  a: 1", """{"a":{"v":1}}""")]
    public void Every_entry_is_read_when_the_count_is_wrong(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // Spec §9.5: key[0:]{f}: with no entry rows decodes to {}.
    [Theory]
    [InlineData("m[0:]{v}:", """{"m":{}}""")]
    [InlineData("m[0:]{v}:\nz: 9", """{"m":{},"z":9}""")]
    [InlineData("[0:]{v}:", "{}")]
    public void No_entries_is_an_empty_object(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Spec §14.1: an entry row is exactly as wide as the field list, in both modes.
    [Theory]
    [InlineData("m[1:]{a,b}:\n  k: 1")]
    [InlineData("m[1:]{a}:\n  k: 1,2")]
    [InlineData("m[1:]{a,n{x,y}}:\n  k: 1,2")]
    [InlineData("m[1:|]{a|b}:\n  k: 1|2|3")]
    [InlineData("m[1:]{a}:\n  k:")]            // a bare "k:" has zero cells
    [InlineData("m[2:]{a,b}:\n  k: 1,2\n  j: 3")]
    public void An_entry_of_the_wrong_width_is_an_error_in_both_modes(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode(toon, new DecodeOptions { Strict = false, LegacyCompatibility = true }));
    }

    // Spec §9.5: a line at entry depth without an unquoted colon is an error, never skipped.
    [Theory]
    [InlineData("u[2:]{x}:\n  a: 1\n  boom")]
    [InlineData("u[1:]{x}:\n  boom\n  a: 1")]
    [InlineData("u[1:]{x}:\n  \"a:b\"")]
    public void A_line_without_a_colon_at_entry_depth_is_an_error_in_both_modes(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // Spec §9.5: unlike a table, a keyed scope ends only by dedent: a colon before the delimiter
    // is still an entry row, and the first colon splits the entry key off.
    [Theory]
    [InlineData("m[2:]{v}:\n  a,b: 5\n  k[2]: 6", """{"m":{"a,b":{"v":5},"k[2]":{"v":6}}}""")]
    [InlineData("m[1:]{v}:\n  \"a:b\": 1", """{"m":{"a:b":{"v":1}}}""")]
    [InlineData("m[2:]{v}:\n  a: []\n  b: x", """{"m":{"a":{"v":"[]"},"b":{"v":"x"}}}""")]
    [InlineData("data[2:]{x}:\n  a: 1\n  b: 2\ncount: 3", """{"data":{"a":{"x":1},"b":{"x":2}},"count":3}""")]
    public void Entry_rows_are_split_at_the_first_unquoted_colon(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Spec §14.4 and §14.3: last write wins for a repeated entry key in non-strict mode only.
    [Fact]
    public void A_repeated_entry_key_is_last_write_wins_only_in_non_strict_mode()
    {
        const string toon = "m[2:]{v}:\n  a: 1\n  a: 2";
        Assert.Equal("""{"m":{"a":{"v":2}}}""", Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }
}

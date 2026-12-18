using System.Text.Json;

namespace ToonFormat.Tests;

// A list-form array is a scope, not a count (TOON_V4_4.md phase 3, gaps C1 and C3; spec §9.4):
// it ends at a shallower line, at the first line at item depth that is not a list item, or at
// the end of the document. The declared [N] is only checked, in strict mode, and a line that
// belongs to no scope is an error in both modes.
public class ListScopeTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Spec §14.4 (1): a declared count never truncates a scope.
    [Theory]
    [InlineData("a[1]:\n  - 1\n  - 2\nb: 9", """{"a":[1,2],"b":9}""")]
    [InlineData("[1]:\n  - a\n  - b", """["a","b"]""")]
    [InlineData("a[0]:\n  - x\n  - y", """{"a":["x","y"]}""")]
    [InlineData("a[1]:\n  - x: 1\n  - x: 2\n    y: 3", """{"a":[{"x":1},{"x":2,"y":3}]}""")]
    [InlineData("a[1]:\n  - [1]:\n    - p\n    - q\n  - r", """{"a":[["p","q"],"r"]}""")]
    [InlineData("a[1]:\n  - [1]: p\n  - -\nb[1]: 2", """{"a":[["p"],"-"],"b":[2]}""")]
    [InlineData("a[1]:\n  -\n  -", """{"a":[{},{}]}""")]
    [InlineData("a[3]:\n  - x\nb: 1", """{"a":["x"],"b":1}""")]
    public void Every_item_is_read_when_the_count_is_wrong(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // Lines that end the list and belong to the enclosing object.
    [Theory]
    [InlineData("a[1]:\n  - x\nb: 1", """{"a":["x"],"b":1}""")]
    [InlineData("a[0]:\nb: 1", """{"a":[],"b":1}""")]
    [InlineData("o:\n  a[1]:\n    - x\n  b: 1", """{"o":{"a":["x"],"b":1}}""")]
    [InlineData("o:\n  a[1]:\n    - x\nb: 1", """{"o":{"a":["x"]},"b":1}""")]
    // A list array as a list item's first field (spec §10): its items stand two levels below the
    // hyphen, and the next field, one level below it, ends the list.
    [InlineData("a[2]:\n  - k[2]:\n      - p\n      - q\n    z: 1\n  - r", """{"a":[{"k":["p","q"],"z":1},"r"]}""")]
    [InlineData("a[1]:\n  - k[1]:\n      - x: 1\n    z: 2", """{"a":[{"k":[{"x":1}],"z":2}]}""")]
    [InlineData("a[1]:\n  - k[0]:\n    z: 1", """{"a":[{"k":[],"z":1}]}""")]
    public void A_list_ends_at_the_first_line_that_is_not_an_item(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Spec §8, §14.2: a line that belongs to no scope is an error in both modes. None of
    // these may be silently dropped.
    [Theory]
    // deeper than the items, under something that opens no scope
    [InlineData("a[1]:\n  - x\n    b: 1")]
    [InlineData("a[2]:\n  - x\n    b: 1\n  - y")]
    [InlineData("a[1]:\n  - [1]: x\n      b: 1")]
    [InlineData("a[1]:\n  - [1]:\n    - x\n      b: 1")]
    [InlineData("a[1]:\n  -\n    b: 1")]
    [InlineData("a[1]:\n  - k: 1\n      b: 2")]
    [InlineData("a[1]:\n  - k[1]: 1\n      b: 2")]
    // at item depth, but not a list item and not a field of anything
    [InlineData("a[1]:\n  - x\n  b: 1")]
    [InlineData("a[1]:\n  - x\n  bare")]
    [InlineData("a[1]:\n  - k: 1\n  bare")]
    [InlineData("[1]:\n  - x\n  b: 1")]
    // after a completed root array
    [InlineData("[1]:\n  - x\njunk: 1")]
    [InlineData("[1]: x\njunk: 1")]
    [InlineData("[0]:\njunk: 1")]
    // the same rule outside lists
    [InlineData("a: 1\n  b: 2")]
    [InlineData("u[1]{a}:\n  1\n    junk: 9")]
    [InlineData("m[1:]{v}:\n  a: 1\n    b: 2")]
    public void A_line_that_belongs_to_no_scope_is_an_error_in_both_modes(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // A jumped list is an error in strict mode, and in non-strict mode its depth is adopted
    // (§14.4 (5), see DepthJumpTests). It is never silently dropped.
    [Theory]
    [InlineData("a[2]:\n      - x\n      - y", """{"a":["x","y"]}""")]
    [InlineData("a[1]:\n  - [1]:\n        - x", """{"a":[["x"]]}""")]
    public void A_depth_jump_is_not_silently_dropped(string toon, string expected)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Keyed entries were already read past the count, so the leftover-line check must not
    // turn them into an error.
    [Theory]
    [InlineData("m[1:]{v}:\n  a: 1\n  b: 2\nz: 9", """{"m":{"a":{"v":1},"b":{"v":2}},"z":9}""")]
    [InlineData("[1:]{v}:\n  a: 1\n  b: 2", """{"a":{"v":1},"b":{"v":2}}""")]
    public void Every_keyed_entry_is_read_when_the_count_is_wrong(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // LegacyCompatibility keeps its tolerance of a line at item depth without "- ", within
    // the declared count, as before.
    [Theory]
    [InlineData("a[2]:\n  x\n  - y", """{"a":["x","y"]}""")]
    [InlineData("a[2]:\n  - x\n  k: v\nb: 1", """{"a":["x","k: v"],"b":1}""")]
    public void The_legacy_option_still_reads_a_misplaced_scalar_as_an_item(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions { LegacyCompatibility = true }));
        Assert.Equal(expected, Decoded(toon, new DecodeOptions { LegacyCompatibility = true, Strict = false }));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // Spec §12: the span that may hold no blank line runs to the last item, however many
    // were declared.
    [Fact]
    public void A_blank_line_between_items_is_ignored_in_non_strict_mode() =>
        Assert.Equal("""{"a":[1,2]}""", Decoded("a[1]:\n  - 1\n\n  - 2", NonStrict));
}

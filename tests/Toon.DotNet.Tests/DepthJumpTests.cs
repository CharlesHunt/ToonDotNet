using System.Text.Json;

namespace ToonFormat.Tests;

// Non-strict recovery from a depth jump (TOON_V4_4.md phase 3, gap C4; spec §14.4 (5), §8): when the
// first line of a nested scope stands deeper than its content depth c, at depth m, m becomes the
// content depth and the scope's lines, down to the first line shallower than c, are read m - c levels
// shallower. A line among them shallower than m is an error. Strict mode rejects every depth jump.
public class DepthJumpTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Every kind of scope: object, list, table, keyed table, and a first field of a list item.
    [Theory]
    [InlineData("a:\n    b: 1", """{"a":{"b":1}}""")]
    [InlineData("a:\n    b: 1\n    c: 2\nd: 3", """{"a":{"b":1,"c":2},"d":3}""")]
    [InlineData("a:\n        b: 1\nc: 2", """{"a":{"b":1},"c":2}""")]
    [InlineData("items[2]:\n    - 1\n    - 2\nz: 3", """{"items":[1,2],"z":3}""")]
    [InlineData("t[2]{a}:\n    1\n    2\nz: 3", """{"t":[{"a":1},{"a":2}],"z":3}""")]
    [InlineData("m[2:]{v}:\n    k: 1\n    j: 2\nz: 3", """{"m":{"k":{"v":1},"j":{"v":2}},"z":3}""")]
    [InlineData("[2]:\n    - 1\n    - 2", "[1,2]")]
    [InlineData("[1]{a}:\n    1", """[{"a":1}]""")]
    [InlineData("o:\n  p:\n      q: 1\n  r: 2", """{"o":{"p":{"q":1},"r":2}}""")]
    [InlineData("l[1]:\n  - k:\n        x: 1", """{"l":[{"k":{"x":1}}]}""")]
    [InlineData("l[1]:\n  - k:\n        x: 1\n    z: 2", """{"l":[{"k":{"x":1},"z":2}]}""")]
    [InlineData("l[1]:\n  - k[1]:\n          - x\n    z: 2", """{"l":[{"k":["x"],"z":2}]}""")]
    [InlineData("l[1]:\n  - k[1]{a}:\n          1\n    z: 2", """{"l":[{"k":[{"a":1}],"z":2}]}""")]
    [InlineData("l[1]:\n  - k[1:]{a}:\n          q: 1\n    z: 2", """{"l":[{"k":{"q":{"a":1}},"z":2}]}""")]
    [InlineData("l[2]:\n  - a: 1\n    b:\n          c: 2\n  - 5", """{"l":[{"a":1,"b":{"c":2}},5]}""")]
    [InlineData("a[1]:\n    - x:\n          y: 1", """{"a":[{"x":{"y":1}}]}""")]
    public void The_depth_of_the_first_line_becomes_the_content_depth(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Strict mode rejects every one of them.
    [Theory]
    [InlineData("a:\n    b: 1")]
    [InlineData("items[2]:\n    - 1\n    - 2")]
    [InlineData("t[1]{a}:\n    1")]
    [InlineData("m[1:]{v}:\n    k: 1")]
    [InlineData("l[1]:\n  - k:\n        x: 1")]
    [InlineData("l[1]:\n  - k[1]:\n          - x")]
    public void Strict_mode_rejects_a_depth_jump(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    // A jump inside an adopted scope adopts again, relative to the shifted depths.
    [Theory]
    [InlineData("a:\n    b: 1\n    c:\n          d: 1", """{"a":{"b":1,"c":{"d":1}}}""")]
    [InlineData("a:\n    b:\n      x: 1\n    c: 2", """{"a":{"b":{"x":1},"c":2}}""")]
    public void A_jump_inside_an_adopted_scope_adopts_again(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // A line below the adopted depth, but not below the scope, is an error (fixtures 25 to 27).
    [Theory]
    [InlineData("a:\n    b: 1\n  c: 2")]
    [InlineData("m[1:]{a}:\n    x: 1\n  y: 2")]
    [InlineData("rows[2]{a}:\n    1\n  x: 9\n    2")]
    [InlineData("items[2]:\n    - 1\n  - 2")]
    [InlineData("l[1]:\n  - k:\n        x: 1\n      y: 2")]
    public void A_line_between_the_scope_and_the_adopted_depth_is_an_error(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // The recovery does not apply where no scope is opened: the line is over-indented (§8).
    [Theory]
    [InlineData("a: 1\n  b: 2")]
    [InlineData("items[1]:\n  - a: 1\n      b: 2")]
    [InlineData("items[1]:\n  - a[2]: 1,2\n      b: 2")]
    [InlineData("items[1]:\n  - a: []\n      b: 2")]
    [InlineData("items[2]:\n  - a\n    b: 1\n  - c")]
    [InlineData("u[1]{a}:\n  1\n    junk: 9")]
    [InlineData("m[1:]{v}:\n  a: 1\n    b: 2")]
    public void No_recovery_without_a_scope(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // Spec-conformant documents are never touched by it.
    [Theory]
    [InlineData("a:\n  b: 1\nc: 2", """{"a":{"b":1},"c":2}""")]
    [InlineData("l[1]:\n  - k:\n      x: 1\n    z: 2", """{"l":[{"k":{"x":1},"z":2}]}""")]
    [InlineData("a:\nb: 1", """{"a":{},"b":1}""")]
    public void A_conforming_document_reads_the_same_in_both_modes(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }
}

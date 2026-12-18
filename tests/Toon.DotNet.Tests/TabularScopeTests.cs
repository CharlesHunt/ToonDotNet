using System.Text.Json;

namespace ToonFormat.Tests;

// A tabular array is a scope, not a count (TOON_V4_4.md phase 3, gaps C1, C2 and E1; spec
// §9.3): every row is read, each row must be as wide as the field list in both modes, a line
// that §9.3 does not make a row ends the table, and "[]" in a cell is just text.
public class TabularScopeTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Spec §14.4 (1): a declared count never truncates a table.
    [Theory]
    [InlineData("t[1]{a}:\n  1\n  2\nz: 9", """{"t":[{"a":1},{"a":2}],"z":9}""")]
    [InlineData("[1]{a}:\n  1\n  2", """[{"a":1},{"a":2}]""")]
    [InlineData("t[0]{a}:\n  1", """{"t":[{"a":1}]}""")]
    [InlineData("t[3]{a}:\n  1\nz: 9", """{"t":[{"a":1}],"z":9}""")]
    [InlineData("o:\n  t[1]{a,b}:\n    1,2\n    3,4\n  z: 9", """{"o":{"t":[{"a":1,"b":2},{"a":3,"b":4}],"z":9}}""")]
    [InlineData("l[1]:\n  - t[1]{a}:\n      1\n      2\n    z: 9", """{"l":[{"t":[{"a":1},{"a":2}],"z":9}]}""")]
    public void Every_row_is_read_when_the_count_is_wrong(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
    }

    [Theory]
    [InlineData("t[0]{a}:\nz: 9", """{"t":[],"z":9}""")]
    [InlineData("t[0]{a}:", """{"t":[]}""")]
    [InlineData("l[1]:\n  - t[0]{a}:\n    z: 9", """{"l":[{"t":[],"z":9}]}""")]
    public void A_table_with_no_rows_is_empty(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Spec §14.1: a row is exactly as wide as the field list, in both modes.
    [Theory]
    [InlineData("t[1]{a,b}:\n  1")]
    [InlineData("t[1]{a}:\n  1,2")]
    [InlineData("t[1]{a,n{x,y}}:\n  1,2")]
    [InlineData("t[1]{a,b}:\n  1,2,3")]
    [InlineData("t[2]{a,b}:\n  1,2\n  3")]
    [InlineData("[1|]{a|b}:\n  1|2|3")]
    public void A_row_of_the_wrong_width_is_an_error_in_both_modes(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode(toon, new DecodeOptions { Strict = false, LegacyCompatibility = true }));
    }

    // Spec §9.3: with the delimiter before the first colon, or no colon at all, a line is a row.
    [Theory]
    [InlineData("t[1]{a,b}:\n  1,x:y", """{"t":[{"a":1,"b":"x:y"}]}""")]
    [InlineData("t[1|]{a|b}:\n  1|x:y", """{"t":[{"a":1,"b":"x:y"}]}""")]
    [InlineData("t[1\t]{a\tb}:\n  1\tx:y", """{"t":[{"a":1,"b":"x:y"}]}""")]
    [InlineData("t[1]{a}:\n  \"12:30\"", """{"t":[{"a":"12:30"}]}""")]
    [InlineData("t[1]{a,b}:\n  \"k: v\",2", """{"t":[{"a":"k: v","b":2}]}""")]
    [InlineData("t[2]{a}:\n  bare\n  - x", """{"t":[{"a":"bare"},{"a":"- x"}]}""")]
    public void A_line_is_a_row_when_no_colon_comes_first(string toon, string expected)
    {
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));
        Assert.Equal(expected, Decoded(toon, NonStrict));
    }

    // Otherwise the line ends the table. At row depth it then belongs to no scope, so it is
    // an error in both modes; it used to be read as a row.
    [Theory]
    [InlineData("t[2]{a,b}:\n  1,2\n  c: 3,4")]
    [InlineData("t[2]{a}:\n  1\n  x: 2")]
    [InlineData("t[1]{a}:\n  12:30")]
    [InlineData("t[1]{a}:\n  x: 1,2")]
    [InlineData("t[1]{a}:\n  \"a,b\": 1")]
    [InlineData("t[1|]{a}:\n  a,b: 1")]
    [InlineData("[1]{a}:\n  k: 1")]
    [InlineData("l[1]:\n  - t[1]{a}:\n      k: 1\n    z: 9")]
    public void A_line_with_a_colon_first_is_not_a_row(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, NonStrict));
    }

    // Spec §9.3 and §4: the empty-array token means that only as a field value, the root or
    // a list item. In a cell or an inline array it is the text "[]".
    [Theory]
    [InlineData("t[1]{a}:\n  []", """{"t":[{"a":"[]"}]}""")]
    [InlineData("t[1]{a,n{x}}:\n  [],[]", """{"t":[{"a":"[]","n":{"x":"[]"}}]}""")]
    [InlineData("a[1]: []", """{"a":["[]"]}""")]
    [InlineData("[2]: [],1", """["[]",1]""")]
    [InlineData("l[1]:\n  - [1]: []", """{"l":[["[]"]]}""")]
    [InlineData("m[2:]{v}:\n  a: []\n  b: x", """{"m":{"a":{"v":"[]"},"b":{"v":"x"}}}""")]
    [InlineData("k: []", """{"k":[]}""")]
    [InlineData("[]", "[]")]
    [InlineData("l[1]:\n  - []", """{"l":[[]]}""")]
    [InlineData("l[1]:\n  - k: []", """{"l":[{"k":[]}]}""")]
    public void Brackets_are_an_empty_array_only_in_value_positions(string toon, string expected) =>
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));

    // Spec §12: the span that may hold no blank line runs to the last row.
    [Fact]
    public void A_blank_line_between_rows_is_checked_to_the_last_row()
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode("t[2]{a}:\n  1\n\n  2"));
        Assert.Equal("""{"t":[{"a":1},{"a":2}]}""", Decoded("t[1]{a}:\n  1\n\n  2", NonStrict));
    }
}

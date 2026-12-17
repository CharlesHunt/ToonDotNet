using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>
/// Line preparation (spec §12, TOON_V4_4.md gaps A1-A7): what happens to a line before it is
/// classified. The spec fixtures cover the main cases; these pin the edges they leave open.
/// Escapes are written out so an invisible character is never typed literally.
/// </summary>
public class LinePreparationTests
{
    private const string Bom = "\uFEFF";
    private const string Nbsp = "\u00A0";

    private static string Json(string toon, DecodeOptions? options = null) =>
        Toon.Decode(toon, options).GetRawText();

    private static string JsonOf(object value) => JsonSerializer.Serialize(value);

    private static DecodeOptions Mode(bool strict) => new() { Strict = strict };

    // A1: exactly one leading byte-order mark is removed.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_document_holding_only_a_byte_order_mark_is_empty(bool strict) =>
        Assert.Equal("{}", Json(Bom, Mode(strict)));

    [Fact]
    public void Only_one_leading_byte_order_mark_is_removed() =>
        Assert.Equal(JsonOf(Bom + "x"), Json(Bom + Bom + "x"));

    // A2: only SP and HTAB are whitespace.

    [Theory]
    [InlineData("\u00A0")] // no-break space
    [InlineData("\u2003")] // em space
    [InlineData("\u3000")] // ideographic space
    [InlineData("\u000C")] // form feed
    [InlineData("\t")]     // HTAB is whitespace, but only SP is trimmed from a value token
    public void A_value_made_of_other_white_space_is_a_string(string value) =>
        Assert.Equal(JsonOf(new Dictionary<string, string> { ["a"] = value }), Json("a: " + value));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_line_holding_only_a_no_break_space_is_content_not_blank(bool strict) =>
        Assert.Throws<InvalidOperationException>(() => Toon.Decode("a: 1\n" + Nbsp + "\nb: 2", Mode(strict)));

    [Fact]
    public void A_document_holding_only_a_no_break_space_is_that_string() =>
        Assert.Equal(JsonOf(Nbsp), Json(Nbsp));

    [Fact]
    public void An_inline_array_value_made_of_a_no_break_space_is_kept() =>
        Assert.Equal(JsonOf(new { a = new[] { Nbsp } }), Json("a[1]: " + Nbsp));

    [Fact]
    public void Legacy_compatibility_still_trims_a_no_break_space_value() =>
        Assert.Equal("{\"a\":{}}", Json("a: " + Nbsp, new DecodeOptions { LegacyCompatibility = true }));

    // White space other than a space, ahead of a quote, is part of an unquoted name. A
    // bracket or colon inside the quoted span that follows still opens no header (spec §5.2).

    private static void DecodesTo(string toon, object expected) =>
        Assert.Equal(JsonOf(expected), JsonSerializer.Serialize(Toon.Decode(toon)));

    [Fact]
    public void A_quoted_bracket_after_a_no_break_space_is_part_of_the_name() =>
        DecodesTo(Nbsp + "\"q[1]\": z", new Dictionary<string, string> { [Nbsp + "\"q[1]\""] = "z" });

    [Fact]
    public void A_quoted_bracket_after_a_tab_in_a_list_item_is_part_of_the_name() =>
        DecodesTo("x[1]:\n  - \t\"q[1]\": z",
            new { x = new[] { new Dictionary<string, string> { ["\t\"q[1]\""] = "z" } } });

    [Fact]
    public void A_quoted_colon_after_a_no_break_space_does_not_end_the_header_name() =>
        DecodesTo(Nbsp + "\"a:b\"[2]: 1,2", new Dictionary<string, int[]> { [Nbsp + "\"a:b\""] = [1, 2] });

    // A3: the first line cannot be indented, in either mode.

    [Theory]
    [InlineData("  a: 1", true)]
    [InlineData("  a: 1", false)]
    [InlineData("  [2]: 1,2", false)]
    [InlineData("# comment\n\n  a: 1", false)]
    [InlineData("\ta: 1", false)]
    public void An_indented_first_line_is_an_error(string toon, bool strict) =>
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, Mode(strict)));

    [Fact]
    public void Less_than_one_indent_level_on_the_first_line_is_depth_zero_when_not_strict() =>
        Assert.Equal("{\"a\":1}", Json(" a: 1", Mode(false)));

    [Fact]
    public void An_indented_comment_before_the_first_line_is_still_a_comment() =>
        Assert.Equal("{\"a\":1}", Json("    # comment\na: 1"));

    // A4: tabs in indentation.

    [Theory]
    [InlineData("a: 1\n\t\nb: 2")]
    [InlineData("a: 1\n  \t\nb: 2")]
    [InlineData("a: 1\n\t  \nb: 2")]
    public void A_line_of_tabs_is_an_error_when_strict_and_blank_when_not(string toon)
    {
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, Mode(true)));
        Assert.Equal("{\"a\":1,\"b\":2}", Json(toon, Mode(false)));
    }

    [Theory]
    [InlineData("a:\n\tb: 1")]         // one tab = one level
    [InlineData("a:\n \tb: 1")]        // one tab + one space (less than a level)
    public void Each_tab_counts_as_one_level_when_not_strict(string toon) =>
        Assert.Equal("{\"a\":{\"b\":1}}", Json(toon, Mode(false)));

    // A5: a blank line is an error only inside a header span.

    [Theory]
    [InlineData("a[2]:\n\n  - 1\n  - 2", "{\"a\":[1,2]}")]
    [InlineData("a[2]:\n\n\n  - 1\n  - 2\n\nb: 3", "{\"a\":[1,2],\"b\":3}")]
    [InlineData("a[2]{x}:\n\n  1\n  2", "{\"a\":[{\"x\":1},{\"x\":2}]}")]
    [InlineData("a[2:]{x}:\n\n  k: 1\n  l: 2", "{\"a\":{\"k\":{\"x\":1},\"l\":{\"x\":2}}}")]
    [InlineData("[2]:\n\n  - 1\n  - 2", "[1,2]")]
    public void A_blank_line_before_the_first_item_row_or_entry_is_ignored(string toon, string expected) =>
        Assert.Equal(expected, Json(toon));

    [Theory]
    [InlineData("a[2]:\n  - 1\n\n  - 2")]
    [InlineData("a[2]{x}:\n  1\n\n  2")]
    [InlineData("a[2:]{x}:\n  k: 1\n\n  l: 2")]
    [InlineData("a[1]:\n  - b[1]:\n\n      - 1")] // inside the outer span
    public void A_blank_line_inside_a_header_span_is_still_an_error_when_strict(string toon) =>
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon));

    // A6: trailing spaces are stripped before anything else; trailing tabs are not.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hyphen_followed_only_by_spaces_is_an_empty_object_item(bool strict) =>
        Assert.Equal("{\"a\":[{},1]}", Json("a[2]:\n  -   \n  - 1", Mode(strict)));

    [Fact]
    public void Trailing_spaces_after_an_array_header_leave_it_in_list_form() =>
        Assert.Equal("{\"a\":[1]}", Json("a[1]:   \n  - 1"));

    [Fact]
    public void A_trailing_tab_is_a_delimiter_and_is_not_stripped() =>
        Assert.Equal("{\"a\":[{\"x\":1,\"y\":\"\"}]}", Json("a[1\t]{x\ty}:\n  1\t  "));

    // A7: syntax characters match as scalar values, whatever follows them.

    [Theory]
    [InlineData("a[1]:\n  - \u0301w", "{\"a\":[\"\u0301w\"]}")]
    [InlineData("a: \"\u0301\"", "{\"a\":\"\u0301\"}")]
    public void A_combining_mark_does_not_hide_a_syntax_character(string toon, string expected)
    {
        using var want = JsonDocument.Parse(expected);
        Assert.Equal(JsonSerializer.Serialize(want.RootElement), JsonSerializer.Serialize(Toon.Decode(toon)));
    }

    // A1, encoder side (spec §7.2): a root string starting with U+FEFF is quoted, or the
    // decoder would take that character for a byte-order mark. Every encoder setting, V3
    // included, because this library's decoder strips it whatever version wrote the text.
    [Theory]
    [InlineData("\uFEFF")]
    [InlineData("\uFEFFabc")]
    public void A_root_string_starting_with_a_byte_order_mark_round_trips(string value)
    {
        foreach (var version in new[] { ToonSpecVersion.V4, ToonSpecVersion.V3 })
        {
            var toon = Toon.Encode(value, new EncodeOptions { SpecVersion = version });

            Assert.Equal("\"" + value + "\"", toon);
            Assert.Equal(value, Toon.Decode(toon).GetString());
        }
    }

    [Fact]
    public void A_byte_order_mark_elsewhere_in_a_string_needs_no_quotes()
    {
        Assert.Equal("a: \uFEFFx", Toon.Encode(new { a = "\uFEFFx" }));
        Assert.Equal("x\uFEFF", Toon.Encode("x\uFEFF"));
    }

    [Fact]
    public void A_first_key_starting_with_a_byte_order_mark_round_trips()
    {
        var value = new Dictionary<string, int> { [Bom + "k"] = 1 };

        Assert.Equal(JsonOf(value), Json(Toon.Encode(value)));
    }
}

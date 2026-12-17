using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>
/// Header grammar and line classification (spec §5.2 and §6, TOON_V4_4.md gaps B1-B5). The
/// spec fixtures cover the main cases; these pin the edges they leave open.
/// </summary>
public class HeaderGrammarTests
{
    private const string Nbsp = "\u00A0";

    private static DecodeOptions Mode(bool strict) => new() { Strict = strict };

    private static void DecodesTo(string toon, string expectedJson, DecodeOptions? options = null)
    {
        using var expected = JsonDocument.Parse(expectedJson);
        Assert.Equal(
            JsonSerializer.Serialize(expected.RootElement),
            JsonSerializer.Serialize(Toon.Decode(toon, options)));
    }

    private static void IsRejected(string toon, bool strict) =>
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, Mode(strict)));

    // A header line that does not match the grammar is an error in BOTH modes.

    [Theory]
    [InlineData("a[1:")]
    [InlineData("a[x]: 1")]
    [InlineData("a[]: 1")]
    [InlineData("a[03]: 1")]
    [InlineData("a[ 1 ]: x")]
    [InlineData("a[1 ]: x")]
    [InlineData("a[2 :]{x}:")]
    [InlineData("a[2|:]{x}:")]
    [InlineData("a[2:]: x")]
    [InlineData("a[1]extra: x")]
    [InlineData("a[1] : x")]
    [InlineData("a [1]: x")]
    [InlineData("a\t[1]: x")]
    [InlineData("\"a\" [1]: x")]
    [InlineData("\"a\"b[1]: x")]
    [InlineData("a[1]{}:")]
    [InlineData("a[1]{x,}:")]
    [InlineData("a[1]{,x}:")]
    [InlineData("a[1]{b{}}:")]
    [InlineData("a[1]{b {c}}:")]
    [InlineData("a[1]{b{c}{d}}:")]
    [InlineData("a[1]{b{c}d}:")]
    [InlineData("a[1]{x}: 1")]
    public void A_malformed_header_is_an_error_in_both_modes(string toon)
    {
        IsRejected(toon, strict: true);
        IsRejected(toon, strict: false);
    }

    [Theory]
    [InlineData("a: 1\nb[x]: 1")]                  // later field
    [InlineData("a[1]:\n  - b[1]extra: 1")]        // list item, first field
    [InlineData("a[1]:\n  - [1]extra: 1")]         // list item, keyless
    public void A_malformed_header_is_an_error_wherever_a_header_may_stand(string toon)
    {
        IsRejected(toon, strict: true);
        IsRejected(toon, strict: false);
    }

    // Quote-aware classification: a bracket or colon inside quotes is text.

    [Theory]
    [InlineData("a: \"[1]: x\"", "{\"a\":\"[1]: x\"}")]
    [InlineData("\"a[1]:\": 2", "{\"a[1]:\":2}")]
    [InlineData("\"a:b\"[1]: x", "{\"a:b\":[\"x\"]}")]
    [InlineData("e\"[1]:\"f: 2", "{\"e\\\"[1]:\\\"f\":2}")]
    [InlineData("x[1]:\n  -   \"a\": 1", "{\"x\":[{\"a\":1}]}")] // extra spaces after the hyphen
    [InlineData("x[1]:\n  -   \"a b\"[1]: y", "{\"x\":[{\"a b\":[\"y\"]}]}")]
    [InlineData("x[1]:\n  -   [1]: y", "{\"x\":[[\"y\"]]}")]
    public void A_bracket_or_colon_inside_quotes_is_part_of_the_text(string toon, string expected) =>
        DecodesTo(toon, expected);

    // An unclosed quote runs to the end of the line, so the line has no unquoted colon.

    [Theory]
    [InlineData("5\" pipe: x")]
    [InlineData("5\" pipe[2]: a,b")]
    public void A_line_with_an_unclosed_quote_is_a_scalar(string toon)
    {
        DecodesTo(toon, JsonSerializer.Serialize(toon));
        IsRejected("a: 1\n" + toon, strict: true);
        IsRejected("a: 1\n" + toon, strict: false);
    }

    // Field names.

    [Fact]
    public void Duplicate_field_names_are_an_error_when_strict_and_last_wins_when_not()
    {
        IsRejected("a[1]{x,x}:\n  1,2", strict: true);
        DecodesTo("a[1]{x,x}:\n  1,2", "{\"a\":[{\"x\":2}]}", Mode(false));
    }

    [Fact]
    public void A_quoted_and_an_unquoted_spelling_are_the_same_field_name() =>
        IsRejected("a[1]{x,\"x\"}:\n  1,2", strict: true);

    [Theory]
    [InlineData("a[1]{x,n{x}}:\n  1,2", "{\"a\":[{\"x\":1,\"n\":{\"x\":2}}]}")] // same name, other level
    [InlineData("a[1]{\"\"}:\n  1", "{\"a\":[{\"\":1}]}")]                       // quoted empty name
    [InlineData("a[1]{ x , y }:\n  1,2", "{\"a\":[{\"x\":1,\"y\":2}]}")]         // spaces around names
    public void Valid_field_lists_still_decode(string toon, string expected) => DecodesTo(toon, expected);

    // A length too large for int still makes a header; its count is simply unmet.

    [Fact]
    public void A_length_beyond_int_range_is_a_count_mismatch_when_strict()
    {
        IsRejected("a[99999999999999999999]: 1", strict: true);
        DecodesTo("a[99999999999999999999]:\n  - 1", "{\"a\":[1]}", Mode(false));
    }

    // Keyless headers: only at the root or, without a field list, as a list item.

    [Theory]
    [InlineData("a:\n  [1]{x}:\n    1")]
    [InlineData("a:\n  [1:]{x}:\n    k: 1")]
    [InlineData("a[1]:\n  - b: 1\n    [0]:")]
    public void A_keyless_header_in_a_field_position_is_an_error(string toon)
    {
        IsRejected(toon, strict: true);
        IsRejected(toon, strict: false);
    }

    // Nothing but spaces may follow a tabular or keyed header.

    [Fact]
    public void Trailing_spaces_after_a_tabular_header_are_allowed() =>
        DecodesTo("a[1]{x}:   \n  1", "{\"a\":[{\"x\":1}]}");

    // LegacyCompatibility widens which white space is trimmed; it does not relax the grammar.

    [Theory]
    [InlineData("a[1]{x}:\t\n  1", "{\"a\":[{\"x\":1}]}")]
    [InlineData("a[1]{x}: \n  1", "{\"a\":[{\"x\":1}]}")]
    [InlineData("[1]{x}: \t \n  1", "[{\"x\":1}]")]
    [InlineData("a[1:]{x}:\t\n  k: 1", "{\"a\":{\"k\":{\"x\":1}}}")]
    public void Only_legacy_compatibility_trims_other_white_space_after_a_tabular_header(string toon, string expected)
    {
        IsRejected(toon, strict: true);
        IsRejected(toon, strict: false);
        DecodesTo(toon, expected, new DecodeOptions { LegacyCompatibility = true });
    }

    [Fact]
    public void Legacy_compatibility_still_trims_a_no_break_space_from_a_key_before_a_bracket() =>
        DecodesTo("a" + Nbsp + "[1]: x", "{\"a\":[\"x\"]}", new DecodeOptions { LegacyCompatibility = true });

    [Theory]
    [InlineData("a [1]: x")]
    [InlineData("a[1]extra: x")]
    [InlineData("a[1]{x}: 1")]
    [InlineData("a[1]{x}:\t9\n  1")] // trimming the tab leaves real content
    public void Legacy_compatibility_does_not_accept_a_malformed_header(string toon) =>
        Assert.Throws<InvalidOperationException>(() =>
            Toon.Decode(toon, new DecodeOptions { LegacyCompatibility = true }));

    // The encoder must never write a header the decoder now rejects (decision 7).

    [Theory]
    [InlineData("{\"a\":[{},{}]}")]
    [InlineData("{\"a\":[{\"m\":{}},{\"m\":{}}]}")]
    [InlineData("{\"a\":[{\"x\":1,\"m\":{}},{\"x\":2,\"m\":{}}]}")]
    [InlineData("[{},{}]")]
    [InlineData("{\"a\":{\"p\":{},\"q\":{}}}")]
    [InlineData("{\"a\":{\"p\":{\"m\":{}},\"q\":{\"m\":{}}}}")]
    [InlineData("{\"a \":[1],\" b\":[{\"c \":1}],\"d\\t\":[2]}")]
    public void Encoder_output_for_empty_objects_and_padded_keys_decodes(string json)
    {
        foreach (var version in new[] { ToonSpecVersion.V4, ToonSpecVersion.V3 })
        {
            var toon = Toon.FromJson(json, new EncodeOptions { SpecVersion = version });

            DecodesTo(toon, json);
        }
    }
}

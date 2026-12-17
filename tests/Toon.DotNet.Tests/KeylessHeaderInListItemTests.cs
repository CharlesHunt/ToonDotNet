using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>
/// A keyless header may carry a field list only at the document root (spec §6,
/// TOON_V4_4.md gaps B5 and D4), so an array inside a list item is written in list form.
/// Legacy shape 3 of decision 2 is the tabular form this library used to write there.
/// </summary>
public class KeylessHeaderInListItemTests
{
    private static DecodeOptions Options(bool strict, bool legacyFormats = false) =>
        new() { Strict = strict, AcceptLegacyToonDotNetFormats = legacyFormats };

    private static void DecodesTo(string toon, string expectedJson, DecodeOptions options)
    {
        using var expected = JsonDocument.Parse(expectedJson);
        Assert.Equal(
            JsonSerializer.Serialize(expected.RootElement),
            JsonSerializer.Serialize(Toon.Decode(toon, options)));
    }

    private static void IsRejected(string toon, DecodeOptions options) =>
        Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon, options));

    [Theory]
    [InlineData("a[1]:\n  - [1]{x}:\n    1", "{\"a\":[[{\"x\":1}]]}")]
    [InlineData("[1]:\n  - [1]{x}:\n    1", "[[{\"x\":1}]]")]
    [InlineData("a[1]:\n  -   [1]{x}:\n    1", "{\"a\":[[{\"x\":1}]]}")]
    [InlineData("a[1]:\n  - [1|]{x|y}:\n    1|2", "{\"a\":[[{\"x\":1,\"y\":2}]]}")]
    [InlineData("a[1]:\n  - [1|]{x,y}:\n    1|2", "{\"a\":[[{\"x\":1,\"y\":2}]]}")] // with shape 1
    [InlineData("a[1]:\n  - [1]:\n    - [1]{x}:\n      1", "{\"a\":[[[{\"x\":1}]]]}")]
    [InlineData("a[1]:\n  - [0]{x}:", "{\"a\":[[]]}")]
    public void A_keyless_tabular_header_in_a_list_item_is_read_only_with_the_legacy_option(string toon, string expected)
    {
        foreach (bool strict in new[] { true, false })
        {
            IsRejected(toon, Options(strict));
            DecodesTo(toon, expected, Options(strict, legacyFormats: true));
        }
    }

    // This library never wrote a keyed header there, so no option reads one.
    [Theory]
    [InlineData("a[1]:\n  - [1:]{x}:\n    k: 1")]
    [InlineData("a[1]:\n  - [2:|]{x}:\n    k: 1\n    j: 2")]
    public void A_keyless_keyed_header_in_a_list_item_is_always_an_error(string toon)
    {
        foreach (bool strict in new[] { true, false })
        foreach (bool legacyFormats in new[] { false, true })
            IsRejected(toon, Options(strict, legacyFormats));
    }

    [Fact]
    public void Legacy_compatibility_alone_does_not_read_it() =>
        IsRejected("a[1]:\n  - [1]{x}:\n    1", new DecodeOptions { LegacyCompatibility = true });

    [Theory]
    [InlineData("[1]{x}:\n  1", "[{\"x\":1}]")]                           // root header
    [InlineData("a[1]:\n  - [2]: 1,2", "{\"a\":[[1,2]]}")]                // no field list
    [InlineData("a[1]:\n  - [1]:\n    - x: 1", "{\"a\":[[{\"x\":1}]]}")]  // list form
    public void Keyless_headers_the_spec_allows_still_decode(string toon, string expected) =>
        DecodesTo(toon, expected, Options(strict: true));

    [Theory]
    [InlineData(ToonSpecVersion.V3)]
    [InlineData(ToonSpecVersion.V4)]
    public void The_encoder_writes_list_form_for_a_uniform_array_in_a_list_item(ToonSpecVersion version)
    {
        const string json = "{\"a\":[[{\"x\":1,\"y\":2},{\"x\":3,\"y\":4}]]}";
        using var source = JsonDocument.Parse(json);

        string toon = Toon.Encode(source.RootElement, new EncodeOptions { SpecVersion = version });

        Assert.Equal("a[1]:\n  - [2]:\n    - x: 1\n      y: 2\n    - x: 3\n      y: 4", toon);
        DecodesTo(toon, json, Options(strict: true));
    }

    // List form writes these fields one by one, so a keyed table under an empty key must
    // keep the key (part of gap F4). Without it the header is keyless.
    [Theory]
    [InlineData("{\"\":{\"a\":{\"x\":1},\"b\":{\"x\":2}}}")]
    [InlineData("{\"o\":{\"\":{\"a\":{\"x\":1},\"b\":{\"x\":2}}}}")]
    public void A_keyed_table_keeps_an_empty_key(string json)
    {
        using var source = JsonDocument.Parse(json);
        string toon = Toon.Encode(source.RootElement);

        Assert.Contains("\"\"[2:]{x}:", toon);
        DecodesTo(toon, json, Options(strict: true));
    }

    // Values that take the other list-item paths once the table becomes a list.
    [Theory]
    [InlineData("[[{\"n\":{\"a\":1,\"b\":2},\"z\":3}]]")]                     // nested object first
    [InlineData("[[{\"z\":3,\"n\":{\"a\":1,\"b\":2}}]]")]                     // nested object later
    [InlineData("[[{\"m\":{\"a\":{\"x\":1},\"b\":{\"x\":2}},\"z\":3}]]")]     // keyed-table shape first
    [InlineData("[[{\"z\":3,\"m\":{\"a\":{\"x\":1},\"b\":{\"x\":2}}}]]")]     // keyed-table shape later
    [InlineData("[[[{\"x\":1}],[{\"x\":2}]]]")]                               // two levels down
    [InlineData("{\"t\":[{\"u\":[[{\"x\":1}]],\"z\":2}]}")]                   // under a first field
    [InlineData("[[{\"a b\":\"c|d\",\"e\":\"f,g\\th\"}]]")]                   // delimiters in values
    [InlineData("[[{\"z\":3,\"\":{\"a\":{\"x\":1},\"b\":{\"x\":2}}}]]")]      // empty key on a keyed table
    public void Nested_uniform_arrays_round_trip_in_every_mode(string json)
    {
        using var source = JsonDocument.Parse(json);
        foreach (var version in new[] { ToonSpecVersion.V3, ToonSpecVersion.V4 })
        foreach (char delimiter in new[] { ',', '\t', '|' })
        {
            string toon = Toon.Encode(source.RootElement,
                new EncodeOptions { SpecVersion = version, Delimiter = delimiter });

            // V3 keeps comma field lists under tab and pipe, which the root and
            // keyed-field tables here would use (decision 8).
            bool legacyFormats = version == ToonSpecVersion.V3 && delimiter != ',';
            DecodesTo(toon, json, Options(strict: true, legacyFormats));
            DecodesTo(toon, json, Options(strict: false, legacyFormats));
        }
    }
}

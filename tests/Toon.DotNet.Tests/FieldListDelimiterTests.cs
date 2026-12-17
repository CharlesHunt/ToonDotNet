using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>
/// Field lists split on the delimiter the bracket declares (spec §6 and §11.2,
/// TOON_V4_4.md gap B6), and legacy shape 1 of decision 2: the comma field list this
/// library used to write under a tab or pipe bracket.
/// </summary>
public class FieldListDelimiterTests
{
    private const string Rows = "[{\"sku\":\"A1\",\"qty\":2},{\"sku\":\"B2\",\"qty\":5}]";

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
    [InlineData("a[1\t]{x\ty}:\n  1\t2", "{\"a\":[{\"x\":1,\"y\":2}]}")]
    [InlineData("a[1|]{x|y}:\n  1|2", "{\"a\":[{\"x\":1,\"y\":2}]}")]
    [InlineData("a[1|]{ x | y }:\n  1|2", "{\"a\":[{\"x\":1,\"y\":2}]}")]
    [InlineData("a[1|]{x|n{y|z}}:\n  1|2|3", "{\"a\":[{\"x\":1,\"n\":{\"y\":2,\"z\":3}}]}")]
    [InlineData("m[1:|]{x|y}:\n  k: 1|2", "{\"m\":{\"k\":{\"x\":1,\"y\":2}}}")]
    [InlineData("a[1|]{\"x|y\"|\"c,d\"}:\n  1|2", "{\"a\":[{\"x|y\":1,\"c,d\":2}]}")]
    [InlineData("a[1]{\"x|y\",\"c\\td\"}:\n  1,2", "{\"a\":[{\"x|y\":1,\"c\\td\":2}]}")]
    [InlineData("a[1]:\n  - t[1|]{x|y}:\n      1|2\n    z: 3", "{\"a\":[{\"t\":[{\"x\":1,\"y\":2}],\"z\":3}]}")]
    public void A_field_list_splits_on_the_declared_delimiter(string toon, string expected)
    {
        foreach (bool strict in new[] { true, false })
        {
            DecodesTo(toon, expected, Options(strict));
            DecodesTo(toon, expected, Options(strict, legacyFormats: true));
        }
    }

    [Theory]
    [InlineData("a[1|]{x,y}:\n  1|2")]
    [InlineData("a[1\t]{x,y}:\n  1\t2")]
    [InlineData("a[1]{x|y}:\n  1")]
    [InlineData("a[1]{x\ty}:\n  1")]
    [InlineData("a[1\t]{x|y}:\n  1")]
    [InlineData("a[1|]{x\ty}:\n  1")]
    [InlineData("a[1|]{x|n{y,z}}:\n  1|2")]
    [InlineData("a[1]{n{y|z}}:\n  1")]
    [InlineData("a[1]{n|{y}}:\n  1")]
    [InlineData("a[1]{x,\ty}:\n  1,2")] // a tab is not padding: only spaces are trimmed
    [InlineData("m[1:|]{x,y}:\n  k: 1|2")]
    public void Another_delimiter_in_a_field_list_is_an_error(string toon)
    {
        IsRejected(toon, Options(strict: true));
        IsRejected(toon, Options(strict: false));
    }

    [Fact]
    public void Legacy_compatibility_still_trims_a_tab_beside_a_field_name() =>
        DecodesTo("a[1]{x,\ty}:\n  1,2", "{\"a\":[{\"x\":1,\"y\":2}]}",
            new DecodeOptions { LegacyCompatibility = true });

    [Theory]
    [InlineData("items[2|]{sku,qty}:\n  A1|2\n  B2|5", "{\"items\":" + Rows + "}")]
    [InlineData("items[2\t]{sku,qty}:\n  A1\t2\n  B2\t5", "{\"items\":" + Rows + "}")]
    [InlineData("[2|]{sku,qty}:\n  A1|2\n  B2|5", Rows)]
    [InlineData("a[1|]{x,n{y,z}}:\n  1|2|3", "{\"a\":[{\"x\":1,\"n\":{\"y\":2,\"z\":3}}]}")]
    [InlineData("m[1:|]{x,y}:\n  k: 1|2", "{\"m\":{\"k\":{\"x\":1,\"y\":2}}}")]
    [InlineData("a[1|]{\"x|y\",z}:\n  1|2", "{\"a\":[{\"x|y\":1,\"z\":2}]}")]
    public void The_legacy_option_reads_a_comma_field_list_under_a_tab_or_pipe_bracket(string toon, string expected)
    {
        foreach (bool strict in new[] { true, false })
        {
            IsRejected(toon, Options(strict));
            DecodesTo(toon, expected, Options(strict, legacyFormats: true));
        }
    }

    // Only a list written wholly with commas is the old shape, and no other rule is relaxed.
    [Theory]
    [InlineData("a[1|]{x,y|z}:\n  1|2|3")]
    [InlineData("a[1|]{x,n{y|z}}:\n  1|2|3")]
    [InlineData("a[1|]{x|n{y,z}}:\n  1|2|3")]
    [InlineData("a[1|]{x,y\tz}:\n  1|2")]
    [InlineData("a[1\t]{x,y|z}:\n  1\t2")]
    [InlineData("a[1]{x|y}:\n  1")]
    [InlineData("a[1\t]{x|y}:\n  1")]
    [InlineData("a[1|]{x,}:\n  1|2")]
    [InlineData("a[1|]{x,x}:\n  1|2")]
    [InlineData("a[1|]{x,y}: 1|2")]
    public void The_legacy_option_reads_nothing_else(string toon) =>
        IsRejected(toon, Options(strict: true, legacyFormats: true));

    [Fact]
    public void Legacy_compatibility_alone_does_not_read_the_old_field_list() =>
        IsRejected("a[1|]{x,y}:\n  1|2", new DecodeOptions { LegacyCompatibility = true });

    private static readonly string Source = JsonSerializer.Serialize(new
    {
        items = new[]
        {
            new { sku = "A1", size = new { w = 1, h = 2 } },
            new { sku = "B,2|3", size = new { w = 3, h = 4 } },
        },
        byName = new { k = new { x = 1, y = 2 }, j = new { x = 3, y = 4 } },
        list = new object[] { new { t = new[] { new { x = 1, y = 2 } }, z = 1 } },
        nested = new object[] { new[] { new { x = 1, y = 2 } } },
    });

    [Theory]
    [InlineData('\t')]
    [InlineData('|')]
    public void V4_writes_field_lists_with_the_document_delimiter(char d)
    {
        using var source = JsonDocument.Parse(Source);
        string toon = Toon.Encode(source.RootElement, new EncodeOptions { Delimiter = d });

        Assert.Contains($"items[2{d}]{{sku{d}size{{w{d}h}}}}:", toon);
        Assert.Contains($"byName[2:{d}]{{x{d}y}}:", toon);
        Assert.Contains($"- t[1{d}]{{x{d}y}}:", toon);
        Assert.Contains($"- [1{d}]:", toon); // no field list in a list item, only the delimiter
        DecodesTo(toon, Source, Options(strict: true));
        DecodesTo(toon, Source, Options(strict: false));
    }

    // Decision 8: readers of 3.x output expect the comma form, so V3 keeps writing it.
    [Theory]
    [InlineData('\t')]
    [InlineData('|')]
    public void V3_keeps_comma_field_lists_which_need_the_legacy_option(char d)
    {
        const string json = "{\"items\":" + Rows + "}";
        using var source = JsonDocument.Parse(json);
        string toon = Toon.Encode(source.RootElement,
            new EncodeOptions { Delimiter = d, SpecVersion = ToonSpecVersion.V3 });

        Assert.Contains($"items[2{d}]{{sku,qty}}:", toon);
        IsRejected(toon, Options(strict: true));
        IsRejected(toon, Options(strict: false));
        DecodesTo(toon, json, Options(strict: true, legacyFormats: true));
    }
}

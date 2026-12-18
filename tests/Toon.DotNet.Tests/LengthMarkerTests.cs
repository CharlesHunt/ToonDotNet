using System.Reflection;
using System.Text.Json;

namespace ToonFormat.Tests;

// The `[#N]` length marker was removed in TOON spec 2.0 (TOON_V4_4.md B2 and G2). The decoder
// rejects it unless DecodeOptions.AcceptLegacyToonDotNetFormats is set (decision 2, shape 2),
// and the encoder no longer writes it under either grammar variant.
public class LengthMarkerTests
{
    private static string Decoded(string toon, DecodeOptions options) =>
        JsonSerializer.Serialize(Toon.Decode(toon, options));

    // Every place a header can stand, with what the legacy option reads there.
    [Theory]
    [InlineData("[#2]: a,b", """["a","b"]""")]
    [InlineData("[#0]:", "[]")]
    [InlineData("[#2|]: a|b", """["a","b"]""")]
    [InlineData("[#2\t]: a\tb", """["a","b"]""")]
    [InlineData("xs[#2]: a,b", """{"xs":["a","b"]}""")]
    [InlineData("\"a b\"[#1]: 1", """{"a b":[1]}""")]
    [InlineData("[#2]{x,y}:\n  1,2\n  3,4", """[{"x":1,"y":2},{"x":3,"y":4}]""")]
    [InlineData("t[#1|]{x|y}:\n  1|2", """{"t":[{"x":1,"y":2}]}""")]
    [InlineData("[#1]:\n  - a", """["a"]""")]
    [InlineData("items[1]:\n  - [#2]: a,b", """{"items":[["a","b"]]}""")]
    [InlineData("items[1]:\n  - xs[#2]: a,b", """{"items":[{"xs":["a","b"]}]}""")]
    public void The_marker_is_read_only_with_the_legacy_option(string toon, string expected)
    {
        foreach (bool strict in new[] { true, false })
        {
            Assert.Throws<InvalidOperationException>(() =>
                Toon.Decode(toon, new DecodeOptions { Strict = strict }));
            Assert.Throws<InvalidOperationException>(() =>
                Toon.Decode(toon, new DecodeOptions { Strict = strict, LegacyCompatibility = true }));
            Assert.Equal(expected,
                Decoded(toon, new DecodeOptions { Strict = strict, AcceptLegacyToonDotNetFormats = true }));
        }
    }

    // The option covers what this library wrote, which is `#` before the length of an array
    // header. No release wrote it on a keyed header, and no other marker was ever readable.
    [Theory]
    [InlineData("[#2:]{a}:\n  k: 1\n  l: 2")]
    [InlineData("m[#1:]{a}:\n  k: 1")]
    [InlineData("[!2]: a,b")]
    [InlineData("[##2]: a,b")]
    [InlineData("[2#]: a,b")]
    [InlineData("[#]: a")]
    [InlineData("[#02]: a,b")]
    [InlineData("[# 2]: a,b")]
    public void Other_forms_are_errors_even_with_the_legacy_option(string toon)
    {
        foreach (bool strict in new[] { true, false })
        foreach (bool legacyFormats in new[] { false, true })
            Assert.Throws<InvalidOperationException>(() => Toon.Decode(toon,
                new DecodeOptions { Strict = strict, AcceptLegacyToonDotNetFormats = legacyFormats }));
    }

    // Only a header's bracket segment is affected.
    [Theory]
    [InlineData("a: \"[#2]: x\"", """{"a":"[#2]: x"}""")]
    [InlineData("\"[#2]\": x", """{"[#2]":"x"}""")]
    [InlineData("xs[1]: \"[#2]\"", """{"xs":["[#2]"]}""")]
    [InlineData("a: [#2]", """{"a":"[#2]"}""")]
    public void The_same_text_elsewhere_is_data(string toon, string expected) =>
        Assert.Equal(expected, Decoded(toon, new DecodeOptions()));

    public static IEnumerable<object[]> Settings() =>
        from delimiter in new[] { ',', '\t', '|' }
        from version in new[] { ToonSpecVersion.V4, ToonSpecVersion.V3 }
        from marker in new[] { '#', '!' }
        select new object[] { delimiter, version, marker };

    // Every encoder path that writes an array header.
    private static readonly string[] Documents =
    [
        "[]",
        "[1,2]",
        """[{"x":1,"y":2}]""",
        """[[1,2],[3]]""",
        """[1,{"a":2},[]]""",
        """{"a":[]}""",
        """{"a":[1,2]}""",
        """{"a":[{"x":1}]}""",
        """{"a":[[1],[{"x":1}],[[2]]]}""",
        """{"a":[{"first":[1,2],"b":1}]}""",
        """{"a":[{"first":[{"x":1}],"b":1}]}""",
        """{"a":[{"first":[[1]],"b":[2]}]}""",
        """{"a":[{"first":[],"b":1}]}""",
        """{"m":{"k":{"a":1},"l":{"a":2}}}""",
    ];

    [Theory]
    [MemberData(nameof(Settings))]
    public void The_encoder_option_has_no_effect(char delimiter, ToonSpecVersion version, char marker)
    {
        foreach (string json in Documents)
        {
            JsonElement input = JsonDocument.Parse(json).RootElement.Clone();
            var plain = new EncodeOptions { Delimiter = delimiter, SpecVersion = version };
#pragma warning disable CS0618 // the obsolete setting is what this test is about
            var marked = new EncodeOptions { Delimiter = delimiter, SpecVersion = version, LengthMarker = marker };
#pragma warning restore CS0618

            Assert.Equal(Toon.Encode(input, plain), Toon.Encode(input, marked));
        }
    }

    [Fact]
    public void The_encoder_option_is_marked_obsolete()
    {
        var attribute = typeof(EncodeOptions).GetProperty("LengthMarker")!.GetCustomAttribute<ObsoleteAttribute>();

        Assert.NotNull(attribute);
        Assert.False(attribute.IsError);
        Assert.Contains("ignored", attribute.Message);
    }
}

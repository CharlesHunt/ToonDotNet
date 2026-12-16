using System.Text.Json;

namespace ToonFormat.Tests;

// Regression tests for the defect recorded in TOON_V4_4.md (section B, "B1 consequence"):
// a string VALUE containing '[' ... ']' followed later by ':' was read by the decoder as an
// array header, even though the encoder quotes it correctly. Depending on the text the
// decoder either threw or silently returned corrupted data (the key came back mangled,
// e.g. {"a":"[1]: x"} -> {"a: \"":["x\""]}).
//
// Every case is an Encode -> Decode round trip, because that is the direction the spec
// fixtures do not exercise. The fix must not change how real headers are read, so the
// control tests below run the same positions with strings that were never affected.
public class HeaderShapedStringRoundTripTests
{
    // Strings that contain a bracket pair followed (later) by a colon.
    public static TheoryData<string> HeaderShapedStrings => new()
    {
        "[1]: x",
        "x[1]: 5",
        "see [1]: Smith 2020",
        "array[3]: x,y,z",
        "[0]:",
        "a[0]:",
        "[ERROR]: disk full",
        "[2026-12-16]: release",
        "Note [2]: see below",
        "[link](http://x.io)",
        "[a]: b",
        "[-1]: x",
        "[01]: x",
        "a{b}: c",
        "[2|]: x",
        "x [3]: y",
    };

    // Strings that never triggered the defect; used as controls.
    public static TheoryData<string> BenignStrings => new()
    {
        "[1]",
        "[]",
        "[INFO] started",
        "[1] first, [2] second",
        "k: v",
        "12:30",
        "plain",
    };

    private static void AssertRoundTrips(object input, DecodeOptions? options = null)
    {
        string toon = Toon.Encode(input);
        JsonElement expected = JsonSerializer.SerializeToElement(input);

        JsonElement actual;
        try
        {
            actual = Toon.Decode(toon, options);
        }
        catch (Exception e)
        {
            Assert.Fail($"Decode threw {e.GetType().Name}: {e.Message.Split('\n')[0]}\nencoded as:\n{toon}");
            return;
        }

        Assert.True(
            JsonSerializer.Serialize(expected) == JsonSerializer.Serialize(actual),
            $"round trip changed the data\nencoded as:\n{toon}\nexpected: {JsonSerializer.Serialize(expected)}\nactual:   {JsonSerializer.Serialize(actual)}");
    }

    // ---- the defect: header-shaped strings in the positions where it occurred ----

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Object_field_value(string s) => AssertRoundTrips(new Dictionary<string, string> { ["a"] = s });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Object_field_value_non_strict(string s) =>
        AssertRoundTrips(new Dictionary<string, string> { ["a"] = s }, new DecodeOptions { Strict = false });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Nested_object_value(string s) => AssertRoundTrips(new { o = new { p = s } });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Field_of_an_object_inside_a_list(string s) =>
        // A scalar sibling forces the list form, so the object is a "- " list item.
        AssertRoundTrips(new { i = new object[] { new { a = s, b = 1 }, 5 } });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void First_field_of_an_object_inside_a_list(string s) =>
        AssertRoundTrips(new { i = new object[] { new { a = s }, 5 } });

    // ---- positions that already worked: must keep working ----

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Root_string(string s) => AssertRoundTrips(s);

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Inline_array_item(string s) => AssertRoundTrips(new { a = new[] { s, "y" } });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Tabular_cell(string s) => AssertRoundTrips(new { r = new[] { new { a = s }, new { a = "y" } } });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Item_of_a_mixed_array(string s) => AssertRoundTrips(new { a = new object[] { s, 5 } });

    [Theory]
    [MemberData(nameof(HeaderShapedStrings))]
    public void Object_key(string s) => AssertRoundTrips(new Dictionary<string, int> { [s] = 1 });

    // ---- controls: the same positions with strings that were never affected ----

    [Theory]
    [MemberData(nameof(BenignStrings))]
    public void Control_object_field_value(string s) => AssertRoundTrips(new Dictionary<string, string> { ["a"] = s });

    [Theory]
    [MemberData(nameof(BenignStrings))]
    public void Control_nested_and_list_item_positions(string s)
    {
        AssertRoundTrips(new { o = new { p = s } });
        AssertRoundTrips(new { i = new object[] { new { a = s, b = 1 }, 5 } });
        AssertRoundTrips(new { a = new[] { s, "y" } });
        AssertRoundTrips(new { r = new[] { new { a = s }, new { a = "y" } } });
    }

    // The fix must not stop real headers being recognized, including a value on the same
    // line as a header, and a real header whose items hold header-shaped text.
    [Fact]
    public void Control_real_headers_still_decode()
    {
        Assert.Equal("{\"a\":[1,2,3]}", JsonSerializer.Serialize(Toon.Decode("a[3]: 1,2,3")));
        Assert.Equal("{\"a\":[]}", JsonSerializer.Serialize(Toon.Decode("a[0]:")));
        Assert.Equal("{\"a\":[{\"x\":1,\"y\":2}]}", JsonSerializer.Serialize(Toon.Decode("a[1]{x,y}:\n  1,2")));
        Assert.Equal("{\"o\":{\"a\":[1,2]}}", JsonSerializer.Serialize(Toon.Decode("o:\n  a[2]: 1,2")));
        Assert.Equal("{\"a\":[\"[1]: x\",\"y\"]}", JsonSerializer.Serialize(Toon.Decode("a[2]: \"[1]: x\",y")));
        Assert.Equal("[1,2]", JsonSerializer.Serialize(Toon.Decode("[2]: 1,2")));
    }
}

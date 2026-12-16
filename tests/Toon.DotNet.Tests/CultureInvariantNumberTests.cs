using System.Globalization;
using System.Text.Json;

namespace ToonFormat.Tests;

// Regression tests for a crash found by the spec-conformance culture guard
// (TOON_V4_4.md, J2): LiteralUtils.TryParseNumber parsed with InvariantCulture but
// re-serialized int/long with a bare ToString(). Under a culture whose NegativeSign is
// U+2212 (sv-SE, nb-NO, fi-FI, ...) every negative integer became "−7" and
// JsonDocument.Parse threw JsonReaderException.
//
// These run under a culture whose minus sign is not ASCII '-'; each test asserts that
// precondition first, so it cannot pass vacuously on a machine where it does not hold.
public class CultureInvariantNumberTests
{
    [Theory]
    [InlineData("sv-SE")]
    [InlineData("nb-NO")]
    [InlineData("fi-FI")]
    public void Negative_numbers_decode_identically_under_a_non_ascii_minus_culture(string cultureName) =>
        UnderCulture(cultureName, () =>
        {
            var root = Toon.Decode("i: -7\nl: -9999999999\nd: -1.5\nz: -0\nbig: -2147483648");

            Assert.Equal("-7", root.GetProperty("i").GetRawText());
            Assert.Equal("-9999999999", root.GetProperty("l").GetRawText());
            Assert.Equal("-1.5", root.GetProperty("d").GetRawText());
            Assert.Equal(0, root.GetProperty("z").GetDouble());
            Assert.Equal(int.MinValue, root.GetProperty("big").GetInt32());
        });

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("nb-NO")]
    [InlineData("fi-FI")]
    public void Negative_numbers_decode_in_every_position_under_a_non_ascii_minus_culture(string cultureName) =>
        UnderCulture(cultureName, () =>
        {
            Assert.Equal(-7, Toon.Decode("-7").GetInt32());                                          // root primitive
            Assert.Equal(new[] { -1, -2 }, Toon.Decode("a[2]: -1,-2").GetProperty("a").EnumerateArray().Select(e => e.GetInt32()));
            var row = Toon.Decode("items[1]{x,y}:\n  -100,-9999999999").GetProperty("items")[0];     // tabular cells
            Assert.Equal(-100, row.GetProperty("x").GetInt32());
            Assert.Equal(-9999999999L, row.GetProperty("y").GetInt64());
            Assert.Equal(-3, Toon.Decode("a[1]:\n  - -3").GetProperty("a")[0].GetInt32());           // list item
        });

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("nb-NO")]
    [InlineData("fi-FI")]
    public void Negative_numbers_round_trip_under_a_non_ascii_minus_culture(string cultureName) =>
        UnderCulture(cultureName, () =>
        {
            var toon = Toon.Encode(new { i = -7, l = -9999999999L, d = -1.5 });
            Assert.Equal("i: -7\nl: -9999999999\nd: -1.5", toon.Replace("\r\n", "\n"));
            Assert.Equal(-9999999999L, Toon.Decode(toon).GetProperty("l").GetInt64());
        });

    private static void UnderCulture(string cultureName, Action body)
    {
        var culture = new CultureInfo(cultureName);
        Assert.True(culture.NumberFormat.NegativeSign != "-",
            $"precondition: {cultureName}'s NegativeSign must not be ASCII '-' for this test to mean anything " +
            $"(it is U+{(int)culture.NumberFormat.NegativeSign[0]:X4} here)");

        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }
}

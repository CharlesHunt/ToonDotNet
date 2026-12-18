using System.Text.Json;

namespace ToonFormat.Tests;

// Number tokens (TOON_V4_4.md phase 4, gap E2; spec §4 and decision 4). A token is a number only when it
// matches /^-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?$/ in ASCII; anything else is a string.
// A number decodes to the same value it always did, written in the shortest form that round-trips
// (1.5000 -> 1.5, 1e6 -> 1000000), unless that would lose digits: then the token's exact text is kept
// (99999999999999999999, 1e999). No exception of another type escapes the decoder.
public class NumberTokenTests
{
    private static readonly DecodeOptions NonStrict = new() { Strict = false };

    // Raw text escapes "+" as \u002B; the relaxed encoder keeps the text readable.
    private static string Json(JsonElement e) => JsonSerializer.Serialize(e,
        new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static JsonElement Value(string token, DecodeOptions? options = null) =>
        Toon.Decode("a: " + token, options).GetProperty("a");

    // Not number tokens: strings, whatever the mode.
    [Theory]
    [InlineData(".5")]
    [InlineData("-.5")]
    [InlineData("1.")]
    [InlineData("-1.")]
    [InlineData("+1")]
    [InlineData("+1.5")]
    [InlineData("+1e2")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("+Infinity")]
    [InlineData("NaN")]
    [InlineData("nan")]
    [InlineData("infinity")]
    [InlineData("0x10")]
    [InlineData("1_000")]
    [InlineData("1e")]
    [InlineData("1e+")]
    [InlineData("1.e5")]
    [InlineData(".e5")]
    [InlineData("1.2.3")]
    [InlineData("--1")]
    [InlineData("-")]
    [InlineData("1e5.5")]
    [InlineData("00")]
    [InlineData("-00")]
    [InlineData("007")]
    [InlineData("٤٢")]            // Arabic-Indic digits
    [InlineData("１２")]          // full-width digits
    [InlineData("1,5")]
    [InlineData("1 5")]
    [InlineData("1e5e5")]
    [InlineData("0b1")]
    [InlineData("1d")]
    [InlineData("1f")]
    [InlineData("1L")]
    public void A_token_outside_the_number_grammar_is_a_string(string token)
    {
        foreach (var options in new[] { new DecodeOptions(), NonStrict })
        {
            var value = Value(token, options);
            Assert.Equal(JsonValueKind.String, value.ValueKind);
            Assert.Equal(token, value.GetString());
        }
    }

    // Every position a primitive can stand in reads tokens the same way.
    [Fact]
    public void Non_numbers_are_strings_in_every_position()
    {
        Assert.Equal("\".5\"", Json(Toon.Decode(".5")));
        Assert.Equal("\"Infinity\"", Json(Toon.Decode("Infinity")));
        Assert.Equal("""["+1","1.","NaN"]""", Json(Toon.Decode("[3]: +1,1.,NaN")));
        Assert.Equal("""{"v":["+1","1.","NaN"]}""", Json(Toon.Decode("v[3]: +1,1.,NaN")));
        Assert.Equal("""{"v":["+1","1.","NaN"]}""", Json(Toon.Decode("v[3]:\n  - +1\n  - 1.\n  - NaN")));
        Assert.Equal("""{"v":[{"a":"+1","b":"NaN"}]}""", Json(Toon.Decode("v[1]{a,b}:\n  +1,NaN")));
        Assert.Equal("""{"v":[{"a":"+1","b":"NaN"}]}""", Json(Toon.Decode("v[1]:\n  - a: +1\n    b: NaN")));
        Assert.Equal("""{"v":{"k":{"a":"+1","b":"NaN"}}}""", Json(Toon.Decode("v[1:]{a,b}:\n  k: +1,NaN")));
    }

    // Numbers in the grammar still read as numbers, with the value they always had.
    [Theory]
    [InlineData("0", "0")]
    [InlineData("-0", "0")]
    [InlineData("42", "42")]
    [InlineData("-42", "-42")]
    [InlineData("1.5", "1.5")]
    [InlineData("1.5000", "1.5")]
    [InlineData("0.5", "0.5")]
    [InlineData("-0.5", "-0.5")]
    [InlineData("0e1", "0")]
    [InlineData("1e6", "1000000")]
    [InlineData("1E6", "1000000")]
    [InlineData("-1E+03", "-1000")]
    [InlineData("2.5e2", "250")]
    [InlineData("3E-02", "0.03")]
    [InlineData("1.0", "1")]
    [InlineData("2147483647", "2147483647")]
    [InlineData("2147483648", "2147483648")]
    [InlineData("-9223372036854775808", "-9223372036854775808")]
    [InlineData("9223372036854775807", "9223372036854775807")]
    public void An_in_range_number_keeps_its_value_in_the_shortest_form(string token, string expected)
    {
        var value = Value(token);
        Assert.Equal(JsonValueKind.Number, value.ValueKind);
        Assert.Equal(expected, value.GetRawText());
    }

    // Round-trip digits (not 17 significant): 9.99, not 9.9900000000000002.
    [Theory]
    [InlineData("9.99")]
    [InlineData("3.14")]
    [InlineData("0.1")]
    [InlineData("0.30000000000000004")]
    [InlineData("123456.789")]
    [InlineData("-2.5")]
    public void A_decimal_is_not_widened_to_seventeen_digits(string token)
    {
        var value = Value(token);
        Assert.Equal(JsonValueKind.Number, value.ValueKind);
        Assert.Equal(token, value.GetRawText());
        Assert.Equal(double.Parse(token, System.Globalization.CultureInfo.InvariantCulture), value.GetDouble());
    }

    // Extremes of a double keep their value (the text may use exponent form).
    [Theory]
    [InlineData("1.7976931348623157E+308")]
    [InlineData("-1.7976931348623157e308")]
    [InlineData("5E-324")]
    [InlineData("0.000001")]
    [InlineData("1e21")]
    public void A_double_at_the_edge_of_its_range_keeps_its_value(string token)
    {
        var value = Value(token);
        Assert.Equal(JsonValueKind.Number, value.ValueKind);
        Assert.Equal(double.Parse(token, System.Globalization.CultureInfo.InvariantCulture), value.GetDouble());
    }

    // Decision 4: what a double or a long cannot hold keeps its exact text, and the token is a number.
    [Theory]
    [InlineData("1e999")]
    [InlineData("-1e999")]
    [InlineData("1E+400")]
    [InlineData("1e-999")]
    [InlineData("-1e-999")]
    [InlineData("99999999999999999999")]
    [InlineData("-99999999999999999999")]
    [InlineData("9223372036854775808")]
    [InlineData("-9223372036854775809")]
    [InlineData("12345678901234567890")]
    [InlineData("1.00000000000000000001")]
    [InlineData("0.12345678901234567890123")]
    [InlineData("123456789012345678901234567890.5")]
    [InlineData("1e99999999999")]
    [InlineData("1e-99999999999")]
    public void A_token_that_would_lose_digits_keeps_its_exact_text(string token)
    {
        foreach (var options in new[] { new DecodeOptions(), NonStrict })
        {
            var value = Value(token, options);
            Assert.Equal(JsonValueKind.Number, value.ValueKind);
            Assert.Equal(token, value.GetRawText());
        }
    }

    // The same, in every position, and through the typed decoder (an integer-valued double stays usable).
    [Fact]
    public void Exact_text_survives_in_every_position()
    {
        Assert.Equal("1e999", Toon.Decode("1e999").GetRawText());
        Assert.Equal("""[1e999,99999999999999999999]""", Toon.Decode("[2]: 1e999,99999999999999999999").GetRawText());
        Assert.Equal("""{"v":[1e999]}""", Toon.Decode("v[1]:\n  - 1e999").GetRawText());
        Assert.Equal("""{"v":[{"a":1e999}]}""", Toon.Decode("v[1]{a}:\n  1e999").GetRawText());
        Assert.Equal("""{"v":[{"a":99999999999999999999}]}""", Toon.Decode("v[1]:\n  - a: 99999999999999999999").GetRawText());
    }

    // Typed decoding of values the old decoder already handled keeps working.
    [Fact]
    public void Typed_decoding_of_in_range_numbers_is_unchanged()
    {
        var r = Toon.Decode<Typed>("i: 1e2\nd: 1.0\nl: 5000000000\nf: 2.50");
        Assert.Equal(100, r.I);
        Assert.Equal(1.0, r.D);
        Assert.Equal(5000000000L, r.L);
        Assert.Equal(2.5, r.F);
    }

    private sealed record Typed(int I, double D, long L, double F);

    // No type of exception other than the library's own may come out of a decode, whatever the token.
    [Theory]
    [InlineData("1e999")]
    [InlineData("Infinity")]
    [InlineData("NaN")]
    [InlineData("-Infinity")]
    [InlineData("1e")]
    [InlineData("0x")]
    public void Decoding_a_token_never_throws(string token)
    {
        foreach (var options in new[] { new DecodeOptions(), NonStrict })
        {
            Toon.Decode("a: " + token, options);
            Toon.Decode("[2]: " + token + "," + token, options);
            Toon.Decode(token, options);
        }
    }

    // A very long number is read in time proportional to its length and keeps its text.
    [Fact]
    public void A_very_long_integer_keeps_its_text()
    {
        var token = "1" + new string('0', 5000);
        var value = Value(token);
        Assert.Equal(JsonValueKind.Number, value.ValueKind);
        Assert.Equal(token, value.GetRawText());
    }

    // Culture must not matter (the grammar is ASCII and the parse is invariant).
    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("tr-TR")]
    public void The_current_culture_does_not_change_the_result(string culture)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
            Assert.Equal("1.5", Value("1.5000").GetRawText());
            Assert.Equal("-0.0001", Value("-1E-04").GetRawText());
            Assert.Equal("99999999999999999999", Value("99999999999999999999").GetRawText());
            Assert.Equal("1,5", Value("\"1,5\"").GetString());
            Assert.Equal(JsonValueKind.String, Value("٤٢").ValueKind);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    // The behavior the Decode XML docs describe for a number that kept its exact text (Copilot's review of #27:
    // GetDecimal() is not "throws for everything that does not fit"). Pinned so the documentation cannot drift.
    [Fact]
    public void The_typed_getters_behave_as_the_Decode_documentation_says()
    {
        // fits a decimal exactly, though not a long
        var big = Value("99999999999999999999");
        Assert.Throws<FormatException>(() => big.GetInt64());
        Assert.Equal(99999999999999999999m, big.GetDecimal());
        Assert.Equal(1e20, big.GetDouble());                       // rounded, no exception

        var precise = Value("1.00000000000000000001");
        Assert.Equal(1.00000000000000000001m, precise.GetDecimal()); // exact
        Assert.Equal(1.0, precise.GetDouble());                      // the digits are gone

        // too large for a decimal: it throws; a double does not
        var huge = Value("1e999");
        Assert.Throws<FormatException>(() => huge.GetDecimal());
        Assert.True(double.IsInfinity(huge.GetDouble()));

        // too small: neither throws, both read 0, and double.IsFinite cannot tell
        var tiny = Value("1e-999");
        Assert.Equal(0m, tiny.GetDecimal());
        Assert.Equal(0.0, tiny.GetDouble());
        Assert.True(double.IsFinite(tiny.GetDouble()));

        // only the raw text is exact
        Assert.Equal("1e-999", tiny.GetRawText());
    }

    // What the encoder writes, the decoder reads back as the same number (the encoder's numbers are all
    // inside the §4 grammar, so the scanner must accept every one of them).
    [Fact]
    public void Every_number_the_encoder_writes_decodes_to_the_same_number()
    {
        var rng = new Random(4404);
        var buffer = new byte[8];
        for (int i = 0; i < 100_000; i++)
        {
            rng.NextBytes(buffer);
            double d = BitConverter.ToDouble(buffer, 0);
            if (double.IsNaN(d) || double.IsInfinity(d))
                continue;
            if (i % 3 == 0)
                d = Math.Round(d % 1e6, rng.Next(0, 7)); // short decimals: 12.5, 0.001, ...

            var back = Toon.Decode(Toon.Encode(new { a = d })).GetProperty("a");
            Assert.Equal(JsonValueKind.Number, back.ValueKind);
            Assert.Equal(d, back.GetDouble());

            long l = BitConverter.ToInt64(buffer, 0);
            var backLong = Toon.Decode(Toon.Encode(new { a = l })).GetProperty("a");
            Assert.Equal(l, backLong.GetInt64());
        }
    }

    // The tab case from the gap list: only U+0020 is trimmed around a token (spec §12), so a tab is part of
    // the token and the token is not a number. Legacy whitespace mode still trims it.
    [Fact]
    public void A_tab_around_a_token_is_not_trimmed()
    {
        var value = Toon.Decode("a:\t5").GetProperty("a");
        Assert.Equal(JsonValueKind.String, value.ValueKind);
        Assert.Equal("\t5", value.GetString());
    }
}

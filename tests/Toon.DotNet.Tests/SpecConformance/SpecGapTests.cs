using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>Ids of the supplementary gap tests, as they appear in <c>KnownFailures.txt</c>.</summary>
internal static class GapIds
{
    public const string H1_InvalidUtf8Throws = "gap/H1-invalid-utf8-throws-in-both-modes";
    public const string H2_StreamEncodeNoBom = "gap/H2-stream-encode-emits-no-bom";
    public const string F3_UnpairedSurrogateThrows = "gap/F3-unpaired-surrogate-throws";
    public const string E2_OutOfRangeLexemePreserved = "gap/E2-out-of-range-number-keeps-lexeme";
    public const string E2_InfinityNanAreStrings = "gap/E2-infinity-and-nan-are-strings";
    public const string F5_ExponentForm = "gap/F5-exponent-form-lowercase-signed";
    public const string G2_LengthMarkerNotEmitted = "gap/G2-length-marker-not-emitted";

    // Cultures the guard runs under; each gets its own ratchet id so one bad culture is listed alone.
    public static readonly string[] GuardCultures = { "sv-SE", "de-DE", "fr-FR", "tr-TR" };

    public static string Culture(string cultureName) => "gap/culture-" + cultureName;

    public static IReadOnlyList<string> All { get; } = typeof(GapIds)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .Concat(GuardCultures.Select(Culture))
        .ToList();
}

/// <summary>Collects every unmet expectation of a gap test so the failure report is complete.</summary>
internal static class Expect
{
    public static void Throws(List<string> misses, string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            return;
        }

        misses.Add(what);
    }

    public static void NoMisses(List<string> misses, string problem) =>
        Assert.True(misses.Count == 0, $"{problem}: {string.Join("; ", misses)}");
}

/// <summary>
/// Gaps from TOON_V4_4.md that the JSON fixtures cannot express (raw bytes, unpaired
/// surrogates, lexeme preservation, deprecated options). Each test states the
/// behavior spec 4.4 requires and runs through the same ratchet as the fixtures:
/// it is listed in <c>KnownFailures.txt</c> while the gap is open, and the suite
/// demands its removal the moment it passes. Every test opens with a positive
/// control so it cannot fail for an unrelated reason such as an unsupported input type.
/// </summary>
public class SpecGapTests
{
    // H1 (§4, §14.2): ill-formed UTF-8 is an error in strict AND non-strict mode;
    // never silently replaced with U+FFFD (spec 4.4's §14.4 no longer allows it).
    [Fact]
    public void H1_ill_formed_utf8_is_an_error_in_both_modes() =>
        SpecRatchet.Check(GapIds.H1_InvalidUtf8Throws, () =>
        {
            var good = Encoding.UTF8.GetBytes("a: xy");
            Assert.Equal("xy", Toon.Decode(new MemoryStream(good)).GetProperty("a").GetString()); // control

            var bad = new byte[] { (byte)'a', (byte)':', (byte)' ', (byte)'x', 0xFF, (byte)'y' };
            var misses = new List<string>();
            foreach (var strict in new[] { true, false })
            {
                var options = new DecodeOptions { Strict = strict };
                var mode = strict ? "strict" : "non-strict";
                Expect.Throws(misses, $"Decode(Stream) {mode}", () => Toon.Decode(new MemoryStream(bad), options));
                Expect.Throws(misses, $"DecodeAsync(Stream) {mode}",
                    () => Toon.DecodeAsync(new MemoryStream(bad), options).GetAwaiter().GetResult());
            }

            Expect.NoMisses(misses, "decoded ill-formed UTF-8 instead of throwing");
        });

    // H2 (§12): encoders MUST NOT emit a byte-order mark.
    [Fact]
    public void H2_stream_encode_does_not_emit_a_byte_order_mark() =>
        SpecRatchet.Check(GapIds.H2_StreamEncodeNoBom, () =>
        {
            var viaString = Encoding.UTF8.GetBytes(Toon.Encode(new { a = 1 }));
            Assert.Equal("a: 1", Encoding.UTF8.GetString(viaString)); // control

            var misses = new List<string>();

            using var sync = new MemoryStream();
            Toon.Encode(new { a = 1 }, sync);
            if (HasBom(sync.ToArray())) misses.Add("Encode(Stream)");

            using var async = new MemoryStream();
            Toon.EncodeAsync(new { a = 1 }, async).GetAwaiter().GetResult();
            if (HasBom(async.ToArray())) misses.Add("EncodeAsync(Stream)");

            Expect.NoMisses(misses, "wrote EF BB BF at the start of the output");
        });

    private static bool HasBom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    // F3 (§3, §13.1): a string or key containing an unpaired surrogate cannot be
    // represented in UTF-8, so encoding it is an error (never emitted or substituted).
    [Fact]
    public void F3_unpaired_surrogates_in_values_and_keys_are_errors() =>
        SpecRatchet.Check(GapIds.F3_UnpairedSurrogateThrows, () =>
        {
            // control: a well-formed surrogate pair (U+1F600) round-trips, as a value and as a key
            // (round trip, not exact text: a non-ASCII key is quoted, which is not what is under test)
            var pair = char.ConvertFromUtf32(0x1F600);
            var back = Toon.Decode(Toon.Encode(new Dictionary<string, object?> { ["k" + pair] = "x" + pair + "y" }));
            Assert.Equal("x" + pair + "y", back.GetProperty("k" + pair).GetString());

            var misses = new List<string>();
            Expect.Throws(misses, "lone high surrogate in a value",
                () => Toon.Encode(new Dictionary<string, object?> { ["a"] = "x\uD800y" }));
            Expect.Throws(misses, "lone low surrogate in a value",
                () => Toon.Encode(new Dictionary<string, object?> { ["a"] = "x\uDC00y" }));
            Expect.Throws(misses, "lone low surrogate in a key",
                () => Toon.Encode(new Dictionary<string, object?> { ["k\uDC00"] = 1 }));
            Expect.NoMisses(misses, "encoded an unpaired surrogate instead of throwing");
        });

    // E2 (§4) with decision 4 in TOON_V4_4.md: a token matching the number grammar always
    // decodes as a JSON number that keeps its exact text. Out-of-range values survive
    // intact; the caller meets the overflow at GetDouble()/GetInt64(), not inside Decode.
    [Fact]
    public void E2_number_tokens_outside_double_range_keep_their_lexeme() =>
        SpecRatchet.Check(GapIds.E2_OutOfRangeLexemePreserved, () =>
        {
            Assert.Equal("1.5", Toon.Decode("a: 1.5").GetProperty("a").GetRawText()); // control

            foreach (var token in new[] { "1e999", "-1e999", "99999999999999999999" })
            {
                var value = Toon.Decode("a: " + token).GetProperty("a");
                Assert.Equal(JsonValueKind.Number, value.ValueKind);
                Assert.Equal(token, value.GetRawText());
            }
        });

    // E2 (§4): Infinity and NaN are not number tokens, so they are plain strings
    // (today they pass double.TryParse and crash with JsonReaderException).
    [Fact]
    public void E2_infinity_and_nan_decode_as_strings() =>
        SpecRatchet.Check(GapIds.E2_InfinityNanAreStrings, () =>
        {
            Assert.Equal("hello", Toon.Decode("a: hello").GetProperty("a").GetString()); // control

            foreach (var token in new[] { "Infinity", "-Infinity", "NaN" })
            {
                var value = Toon.Decode("a: " + token).GetProperty("a");
                Assert.Equal(JsonValueKind.String, value.ValueKind);
                Assert.Equal(token, value.GetString());
            }
        });

    // F5 (§2): outside [1e-6, 1e21) an encoder MAY use exponent notation and SHOULD use a
    // lowercase `e` with an explicit exponent sign for byte-for-byte determinism.
    // This is a SHOULD, not a MUST; today 1e-7 encodes as `1e-07`.
    [Fact]
    public void F5_exponent_notation_is_lowercase_with_explicit_sign_and_no_padding() =>
        SpecRatchet.Check(GapIds.F5_ExponentForm, () =>
        {
            Assert.Equal("a: 0.1", Toon.Encode(new { a = 0.1 })); // control
            Assert.Equal("a: 0.000001", Toon.Encode(new { a = 1e-6 })); // lower edge of canonical decimal range

            Assert.Equal("a: 1e-7", Toon.Encode(new { a = 1e-7 }));
            Assert.Equal("a: 1e+21", Toon.Encode(new { a = 1e21 }));
        });

    // G2 (§6, removed in spec 2.0): the `[#N]` length marker no longer exists.
    // EncodeOptions.LengthMarker will become [Obsolete] and stop emitting it
    // (TOON_V4_4.md phase 6); add a #pragma warning disable CS0618 here at that point.
    [Fact]
    public void G2_length_marker_option_does_not_change_the_output() =>
        SpecRatchet.Check(GapIds.G2_LengthMarkerNotEmitted, () =>
        {
            var input = new { a = new[] { 1, 2 } };
            Assert.Equal("a[2]: 1,2", Toon.Encode(input)); // control

            Assert.Equal("a[2]: 1,2", Toon.Encode(input, new EncodeOptions { LengthMarker = '#' }));
        });

    // Culture guard: no fixture's outcome may depend on the thread's culture (A7 and the
    // wider InvariantCulture hygiene). sv-SE (U+2212 as the minus sign), de-DE/fr-FR
    // (decimal comma, NBSP separators) and tr-TR (dotless i) are the classic ways a
    // missing InvariantCulture shows up.
    //
    // KNOWN BUG, found while building this harness (not in the spec 4.4 gap list): under
    // sv-SE, decoding any negative integer throws JsonReaderException. LiteralUtils
    // .TryParseNumber parses with InvariantCulture but re-serializes with a bare
    // `intValue.ToString()` / `longValue.ToString()` (LiteralUtils.cs, lines 93 and 100), so
    // the minus becomes U+2212 and JsonDocument.Parse rejects it. Same for nb-NO, fi-FI and
    // any other culture whose NegativeSign is not ASCII '-'. Listed in KnownFailures.txt.
    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("tr-TR")]
    public void Fixture_outcomes_do_not_depend_on_the_current_culture(string cultureName) =>
        SpecRatchet.Check(GapIds.Culture(cultureName), () =>
        {
            var baseline = SpecFixtures.All.ToDictionary(c => c.Id, c => Outcome(c), StringComparer.Ordinal);

            var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
            List<string> differences;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
                differences = SpecFixtures.All
                    .Where(c => Outcome(c) != baseline[c.Id])
                    .Select(c => c.Id)
                    .ToList();
            }
            finally
            {
                (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
            }

            Assert.True(differences.Count == 0,
                $"{differences.Count} fixture(s) behave differently under {cultureName}: " +
                string.Join(", ", differences.Take(15)));
        });

    // The observable result of a case (output text or the error), independent of pass/fail.
    private static string Outcome(SpecFixtureCase c)
    {
        try
        {
            return c.Direction == "decode"
                ? "ok:" + Toon.Decode(c.Input.GetString()!, new DecodeOptions { Indent = c.IndentSize, Strict = c.Strict }).GetRawText()
                : "ok:" + Toon.Encode(c.Input, new EncodeOptions { Indent = c.IndentSize, Delimiter = c.Delimiter });
        }
        catch (Exception e)
        {
            return "error:" + e.GetType().Name;
        }
    }
}

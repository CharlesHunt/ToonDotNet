using System.Text.Json;
using Xunit.Sdk;

namespace ToonFormat.Tests;

/// <summary>
/// Runs every vendored spec fixture (spec v4.4.0, 564 cases) against the library,
/// one xUnit case per fixture, through the known-failures ratchet
/// (<see cref="SpecRatchet"/>). See TOON_V4_4.md for the plan that empties the list.
/// </summary>
public class SpecConformanceTests
{
    public static IEnumerable<object[]> DecodeCaseIds() => Ids("decode");

    public static IEnumerable<object[]> EncodeCaseIds() => Ids("encode");

    private static IEnumerable<object[]> Ids(string direction) =>
        SpecFixtures.All.Where(c => c.Direction == direction).Select(c => new object[] { c.Id });

    [Theory]
    [MemberData(nameof(DecodeCaseIds))]
    public void Decode_fixture(string id) =>
        SpecRatchet.Check(id, () => RunDecode(SpecFixtures.ById[id]));

    [Theory]
    [MemberData(nameof(EncodeCaseIds))]
    public void Encode_fixture(string id) =>
        SpecRatchet.Check(id, () => RunEncode(SpecFixtures.ById[id]));

    // TOON_V4_4.md decision 2, constraint (b): the legacy option may only turn errors
    // into successful decodes.
    [Fact]
    public void The_legacy_format_option_does_not_change_any_successful_decode()
    {
        int compared = 0;
        var changed = new List<string>();
        foreach (var c in SpecFixtures.All.Where(c => c.Direction == "decode"))
        {
            var input = c.Input.GetString()!;
            string expected;
            try
            {
                expected = Toon.Decode(input, new DecodeOptions { Indent = c.IndentSize, Strict = c.Strict }).GetRawText();
            }
            catch (Exception) // Infinity still escapes as JsonReaderException (gap E2)
            {
                continue;
            }

            compared++;
            var options = new DecodeOptions { Indent = c.IndentSize, Strict = c.Strict, AcceptLegacyToonDotNetFormats = true };
            if (Toon.Decode(input, options).GetRawText() != expected) changed.Add(c.Id);
        }

        Assert.True(compared > 200, $"only {compared} fixtures decoded");
        Assert.Empty(changed);
    }

    /// <summary>Throws (Assert.Fail) when the library's behavior differs from the fixture.</summary>
    internal static void RunDecode(SpecFixtureCase c)
    {
        var options = new DecodeOptions { Indent = c.IndentSize, Strict = c.Strict };
        var input = c.Input.GetString()!;

        JsonElement got = default;
        Exception? error = null;
        try
        {
            got = Toon.Decode(input, options);
        }
        catch (Exception e)
        {
            error = e;
        }

        if (c.ShouldError)
        {
            if (error == null) Assert.Fail($"{Describe(c)}: expected an error but decoded {got.GetRawText()}");
            return;
        }

        if (error != null)
            Assert.Fail($"{Describe(c)}: unexpected {error.GetType().Name}: {error.Message}");

        var diff = SpecJson.Diff(c.Expected, got);
        if (diff != null) Assert.Fail($"{Describe(c)}: {diff}");
    }

    /// <summary>Throws (Assert.Fail) when the library's behavior differs from the fixture.</summary>
    internal static void RunEncode(SpecFixtureCase c)
    {
        var options = new EncodeOptions { Indent = c.IndentSize, Delimiter = c.Delimiter };

        string? got = null;
        Exception? error = null;
        try
        {
            got = Toon.Encode(c.Input, options);
        }
        catch (Exception e)
        {
            error = e;
        }

        if (c.ShouldError)
        {
            if (error == null) Assert.Fail($"{Describe(c)}: expected an error but encoded {Show(got)}");
            return;
        }

        if (error != null)
            Assert.Fail($"{Describe(c)}: unexpected {error.GetType().Name}: {error.Message}");

        var expected = c.Expected.GetString();
        if (!string.Equals(expected, got, StringComparison.Ordinal))
            Assert.Fail($"{Describe(c)}: expected {Show(expected)}, got {Show(got)}");
    }

    private static string Describe(SpecFixtureCase c) =>
        $"{c.Id} (§{c.SpecSection}, min {c.MinSpecVersion}, strict={c.Strict}) \"{c.Name}\" input {Show(c.Input.ValueKind == JsonValueKind.String ? c.Input.GetString() : c.Input.GetRawText())}";

    internal static string Show(string? s) =>
        s == null
            ? "null"
            : "\"" + s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
}

/// <summary>Checks on the harness itself, so a bad vendoring or a stale list cannot pass quietly.</summary>
public class SpecHarnessInventoryTests
{
    [Fact]
    public void Vendored_fixture_set_is_complete()
    {
        // 14 decode + 9 encode files in spec v4.4.0; 564 cases in total.
        Assert.Equal(14, SpecFixtures.FileCount("decode"));
        Assert.Equal(9, SpecFixtures.FileCount("encode"));
        Assert.Equal(564, SpecFixtures.All.Count);
        Assert.Equal(SpecFixtures.All.Count, SpecFixtures.ById.Count); // ids are unique
    }

    [Fact]
    public void KnownFailures_has_no_duplicate_ids()
    {
        Assert.Empty(SpecRatchet.Duplicates);
    }

    [Fact]
    public void KnownFailures_has_no_stale_ids()
    {
        var gapIds = GapIds.All.ToHashSet(StringComparer.Ordinal);
        var stale = SpecRatchet.Known
            .Where(id => !SpecFixtures.ById.ContainsKey(id) && !gapIds.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        Assert.True(stale.Count == 0,
            "KnownFailures.txt lists ids that are neither fixtures nor gap tests: " + string.Join(", ", stale));
    }
}

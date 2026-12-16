using System.Text.Json;

namespace ToonFormat.Tests;

/// <summary>
/// One case from the vendored TOON spec conformance fixtures
/// (<c>Fixtures/spec-4.4.0</c>, see the VERSION file there).
/// </summary>
internal sealed record SpecFixtureCase(
    string Id,
    string Direction,
    string File,
    int Index,
    string Name,
    string SpecSection,
    string MinSpecVersion,
    bool ShouldError,
    int IndentSize,
    bool Strict,
    char Delimiter,
    JsonElement Input,
    JsonElement Expected)
{
    public override string ToString() => Id;
}

/// <summary>
/// Loads the vendored fixtures. Case ids look like <c>decode/arrays-nested#18</c>
/// (direction / file name without extension # zero-based index in the file) and
/// are the keys used by <c>KnownFailures.txt</c>.
/// Anything the loader does not understand (an unknown case key or option) is an
/// error, so a future fixture update cannot be silently half-applied.
/// </summary>
internal static class SpecFixtures
{
    private static readonly HashSet<string> CaseKeys = new(StringComparer.Ordinal)
    {
        "name", "input", "expected", "shouldError", "specSection", "minSpecVersion", "note", "options",
    };

    private static readonly HashSet<string> OptionKeys = new(StringComparer.Ordinal)
    {
        "indentSize", "strict", "delimiter",
    };

    public static string Root { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures", "spec-4.4.0");

    public static IReadOnlyList<SpecFixtureCase> All { get; } = Load();

    public static IReadOnlyDictionary<string, SpecFixtureCase> ById { get; } =
        All.ToDictionary(c => c.Id, StringComparer.Ordinal);

    public static int FileCount(string direction) =>
        Directory.GetFiles(Path.Combine(Root, direction), "*.json").Length;

    private static List<SpecFixtureCase> Load()
    {
        var cases = new List<SpecFixtureCase>();
        foreach (var direction in new[] { "decode", "encode" })
        {
            var files = Directory.GetFiles(Path.Combine(Root, direction), "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (var file in files)
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(file));
                var fileVersion = doc.RootElement.GetProperty("version").GetString()!;
                var index = -1;
                foreach (var t in doc.RootElement.GetProperty("tests").EnumerateArray())
                {
                    index++;
                    var id = $"{direction}/{stem}#{index}";
                    foreach (var p in t.EnumerateObject())
                    {
                        if (!CaseKeys.Contains(p.Name))
                            throw new NotSupportedException($"{id}: unknown fixture key '{p.Name}'");
                    }

                    var indent = 2;
                    var strict = true;
                    var delimiter = ',';
                    if (t.TryGetProperty("options", out var o))
                    {
                        foreach (var p in o.EnumerateObject())
                        {
                            if (!OptionKeys.Contains(p.Name))
                                throw new NotSupportedException($"{id}: unknown fixture option '{p.Name}'");
                        }

                        if (o.TryGetProperty("indentSize", out var i)) indent = i.GetInt32();
                        if (o.TryGetProperty("strict", out var s)) strict = s.GetBoolean();
                        if (o.TryGetProperty("delimiter", out var d))
                        {
                            var ds = d.GetString()!;
                            if (ds.Length != 1)
                                throw new NotSupportedException($"{id}: delimiter '{ds}' is not a single character");
                            delimiter = ds[0];
                        }
                    }

                    cases.Add(new SpecFixtureCase(
                        id,
                        direction,
                        stem,
                        index,
                        t.GetProperty("name").GetString()!,
                        t.GetProperty("specSection").GetString()!,
                        t.TryGetProperty("minSpecVersion", out var mv) ? mv.GetString()! : fileVersion,
                        t.TryGetProperty("shouldError", out var se) && se.GetBoolean(),
                        indent,
                        strict,
                        delimiter,
                        t.GetProperty("input").Clone(),
                        t.GetProperty("expected").Clone()));
                }
            }
        }

        return cases;
    }
}

/// <summary>
/// JSON-model equality as the spec defines it for the fixtures: object keys
/// compared in order, <c>-0</c> equals <c>0</c>, strings by their unescaped
/// value (never by raw text, which produced false failures in the first
/// throwaway runner), numbers by mathematical value.
/// </summary>
internal static class SpecJson
{
    /// <returns><c>null</c> when equal; otherwise a description of the first difference.</returns>
    public static string? Diff(JsonElement expected, JsonElement actual, string path = "$")
    {
        if (expected.ValueKind != actual.ValueKind)
            return $"{path}: expected {expected.ValueKind} {Short(expected)}, got {actual.ValueKind} {Short(actual)}";

        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var e = expected.EnumerateObject().ToList();
                var a = actual.EnumerateObject().ToList();
                for (var i = 0; i < Math.Min(e.Count, a.Count); i++)
                {
                    if (!string.Equals(e[i].Name, a[i].Name, StringComparison.Ordinal))
                        return $"{path}: key #{i} expected \"{e[i].Name}\", got \"{a[i].Name}\"";
                    var d = Diff(e[i].Value, a[i].Value, $"{path}.{e[i].Name}");
                    if (d != null) return d;
                }

                return e.Count == a.Count ? null : $"{path}: expected {e.Count} keys, got {a.Count}";
            }
            case JsonValueKind.Array:
            {
                var e = expected.EnumerateArray().ToList();
                var a = actual.EnumerateArray().ToList();
                for (var i = 0; i < Math.Min(e.Count, a.Count); i++)
                {
                    var d = Diff(e[i], a[i], $"{path}[{i}]");
                    if (d != null) return d;
                }

                return e.Count == a.Count ? null : $"{path}: expected {e.Count} items, got {a.Count}";
            }
            case JsonValueKind.String:
                return string.Equals(expected.GetString(), actual.GetString(), StringComparison.Ordinal)
                    ? null
                    : $"{path}: expected {Short(expected)}, got {Short(actual)}";
            case JsonValueKind.Number:
                return NumbersEqual(expected, actual)
                    ? null
                    : $"{path}: expected {Short(expected)}, got {Short(actual)}";
            default: // true, false, null: the kind is the value
                return null;
        }
    }

    // Numbers are compared as IEEE doubles (so -0 == 0), which is the semantics the
    // fixtures were generated under (a JavaScript reference implementation). Comparing
    // exact decimals instead flags 9.99 vs 9.9900000000000002 (the same double); that
    // lossy text is a real gap (E2), but it is tested on its own in SpecGapTests and must
    // not be double-counted here. Values outside double range fall back to exact decimal,
    // then to raw text.
    private static bool NumbersEqual(JsonElement a, JsonElement b)
    {
        if (a.TryGetDouble(out var fa) && b.TryGetDouble(out var fb) && double.IsFinite(fa) && double.IsFinite(fb))
            return fa == fb;
        if (a.TryGetDecimal(out var da) && b.TryGetDecimal(out var db)) return da == db;
        return string.Equals(a.GetRawText(), b.GetRawText(), StringComparison.Ordinal);
    }

    private static string Short(JsonElement e)
    {
        var s = e.GetRawText();
        return s.Length <= 120 ? s : s[..120] + "...";
    }
}

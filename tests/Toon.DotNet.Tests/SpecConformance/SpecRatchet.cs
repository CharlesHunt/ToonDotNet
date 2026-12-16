using Xunit.Sdk;

namespace ToonFormat.Tests;

/// <summary>
/// The known-failures ratchet. <c>KnownFailures.txt</c> lists every case the
/// library is known not to satisfy yet. A check fails when
/// (a) a case that is NOT on the list fails (a regression, or a new gap), or
/// (b) a case that IS on the list now passes (remove it; the list only shrinks).
/// A listed case that still fails reports as passing, so the suite stays green
/// while the gap is open and goes red the moment either side changes.
/// Each id is a fixture id (<c>decode/numbers#10</c>) or a gap-test id
/// (<c>gap/H2-encode-stream-no-bom</c>, see <see cref="GapIds"/>).
/// </summary>
internal static class SpecRatchet
{
    public static string FilePath { get; } =
        Path.Combine(AppContext.BaseDirectory, "SpecConformance", "KnownFailures.txt");

    private static readonly Lazy<(HashSet<string> Ids, List<string> Duplicates)> Loaded = new(Load);

    public static IReadOnlySet<string> Known => Loaded.Value.Ids;

    public static IReadOnlyList<string> Duplicates => Loaded.Value.Duplicates;

    public static void Check(string id, Action body)
    {
        Exception? failure = null;
        try
        {
            body();
        }
        catch (Exception e)
        {
            failure = e;
        }

        var known = Known.Contains(id);
        if (failure != null && !known)
        {
            throw new XunitException(
                $"[{id}] fails and is not in KnownFailures.txt:{Environment.NewLine}{failure.Message}", failure);
        }

        if (failure == null && known)
        {
            throw new XunitException(
                $"[{id}] now passes. Remove it from KnownFailures.txt (the ratchet only shrinks).");
        }
    }

    private static (HashSet<string>, List<string>) Load()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var dups = new List<string>();
        foreach (var raw in File.ReadAllLines(FilePath))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue; // comment lines; ids start with a letter
            var id = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0];
            if (!ids.Add(id)) dups.Add(id);
        }

        return (ids, dups);
    }
}

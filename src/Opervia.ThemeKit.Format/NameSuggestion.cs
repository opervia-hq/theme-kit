namespace Opervia.ThemeKit.Format;

/// <summary>"Did you mean …?" for a name that isn't known: the one known name close enough to be a likely typo.</summary>
internal static class NameSuggestion
{
    /// <summary>
    /// The candidate nearest to <paramref name="name"/>: one that differs only in case, or else the single one within
    /// a small edit distance (one edit for names up to four characters, two up to eight, three beyond; a swap of two
    /// neighbouring characters is one edit). Null when there is none, or when two are equally close.
    /// </summary>
    public static string? Closest(string name, IEnumerable<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(name);
        var names = candidates.Where(c => c != name).Distinct(StringComparer.Ordinal).ToList();

        var sameLetters = names.Where(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (sameLetters.Count == 1)
        {
            return sameLetters[0];
        }

        var allowed = name.Length <= 4 ? 1 : name.Length <= 8 ? 2 : 3;
        var best = names
            .Select(c => (Name: c, Distance: Distance(name.ToLowerInvariant(), c.ToLowerInvariant())))
            .Where(c => c.Distance <= allowed)
            .GroupBy(c => c.Distance)
            .OrderBy(g => g.Key)
            .FirstOrDefault();

        return best is not null && best.Count() == 1 ? best.First().Name : null;
    }

    /// <summary>Edit distance with neighbouring swaps (optimal string alignment).</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }
}

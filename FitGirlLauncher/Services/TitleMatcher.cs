namespace FitGirlLauncher.Services;

/// <summary>
/// Scores how well a store/search result name matches a cleaned folder title.
/// Pure + static so it's easy to test. Used to pick the best Steam search hit
/// (instead of blindly taking the first) and to flag doubtful matches.
/// </summary>
public static class TitleMatcher
{
    /// <summary>Scores at or above this are trusted; below it the match is flagged for a parent to check.</summary>
    public const int ConfidentScore = 80;

    /// <summary>
    /// 0–100. Exact (after normalizing case, punctuation and roman numerals) = 100.
    /// One name is the other plus a subtitle ("Volkolak" vs "Volkolak: The Will of Gods") = 85.
    /// Otherwise word overlap, scaled to at most 70 — so "Curiosity" vs
    /// "Touhou: Scarlet Curiosity" lands well below the confident line.
    /// </summary>
    public static int Score(string? title, string? candidate)
    {
        var a = Normalize(title ?? "");
        var b = Normalize(candidate ?? "");
        if (a.Length == 0 || b.Length == 0)
            return 0;
        if (a == b)
            return 100;
        if (b.StartsWith(a + " ", StringComparison.Ordinal) || a.StartsWith(b + " ", StringComparison.Ordinal))
        {
            // "Hades" vs "Hades 2": a lone trailing number is a different game in the
            // series, not a subtitle.
            var extra = (a.Length > b.Length ? a[(b.Length + 1)..] : b[(a.Length + 1)..]);
            return extra.All(char.IsDigit) ? 60 : 85;
        }

        var wordsA = a.Split(' ');
        var wordsB = b.Split(' ');

        // Every word of the shorter name appears, in order, in the longer one, and both
        // start the same way: "A Rat's Quest - Season 1" vs "A Rat's Quest - The Way
        // Back Home | Season 1". The same-start rule keeps "Curiosity" from passing as
        // "Touhou: Scarlet Curiosity".
        var (shorter, longer) = wordsA.Length <= wordsB.Length ? (wordsA, wordsB) : (wordsB, wordsA);
        if (shorter.Length >= 2 && shorter[0] == longer[0] && IsInOrder(shorter, longer))
            return 82;

        var common = wordsA.Intersect(wordsB).Count();
        if (common == 0)
            return 0;
        var dice = 2.0 * common / (wordsA.Distinct().Count() + wordsB.Distinct().Count());
        return (int)Math.Round(dice * 70);
    }

    private static bool IsInOrder(string[] needle, string[] haystack)
    {
        var j = 0;
        foreach (var word in haystack)
        {
            if (j < needle.Length && word == needle[j])
                j++;
        }
        return j == needle.Length;
    }

    public static bool IsConfident(string? title, string? candidate) =>
        Score(title, candidate) >= ConfidentScore;

    /// <summary>Lowercase, accents removed ("Café" = "Cafe"), letters/digits only
    /// (everything else is a single space), roman numerals I–X as digits, "&amp;" as "and".</summary>
    public static string Normalize(string title)
    {
        var t = RemoveAccents(title).ToLowerInvariant().Replace("&", " and ");
        var chars = new char[t.Length];
        var len = 0;
        foreach (var c in t)
        {
            if (char.IsLetterOrDigit(c))
                chars[len++] = c;
            else if (c is '\'' or '’')
                continue; // "Baldur's" == "Baldurs"
            else if (len > 0 && chars[len - 1] != ' ')
                chars[len++] = ' ';
        }
        t = new string(chars, 0, len).Trim();

        var parts = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (RomanNumerals.TryGetValue(parts[i], out var number))
                parts[i] = number.ToString();
        }
        return string.Join(' ', parts);
    }

    private static string RemoveAccents(string s)
    {
        var decomposed = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC);
    }

    private static readonly Dictionary<string, int> RomanNumerals = new()
    {
        ["i"] = 1, ["ii"] = 2, ["iii"] = 3, ["iv"] = 4, ["v"] = 5,
        ["vi"] = 6, ["vii"] = 7, ["viii"] = 8, ["ix"] = 9, ["x"] = 10
    };
}

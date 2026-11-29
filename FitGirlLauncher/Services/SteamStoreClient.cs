using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace FitGirlLauncher.Services;

/// <summary>A game hit from Steam's store search (title → App ID).</summary>
public record SteamSearchHit(int AppId, string Name);

/// <summary>Store details for an App ID: matched name, short description, screenshot
/// URLs (full-res + smaller strip thumbs), and the store cover used as an art fallback.</summary>
public record SteamAppDetails(
    int AppId,
    string Name,
    string ShortDescription,
    IReadOnlyList<string> ScreenshotUrls,
    IReadOnlyList<string> ScreenshotThumbUrls,
    string CoverImageUrl,
    SteamExtras Extras);

/// <summary>Extra store facts shown on the detail page: genres, release date, and the
/// age rating (ESRB, else PEGI, else Steam's own age gate) so a parent can see at a
/// glance whether a game suits the kids.</summary>
public record SteamExtras(
    IReadOnlyList<string> Genres,
    string? ReleaseDate,
    string? AgeRating,
    string? AgeRatingNotes,
    long? StorageMb = null);

/// <summary>
/// Keyless Steam storefront API:
///   GET /api/storesearch/?term={title}&amp;l=english&amp;cc=us  → title → App ID
///   GET /api/appdetails?appids={appid}&amp;l=english             → description + screenshots
/// Steam rate-limits appdetails to roughly 200 calls / 5 min per IP and answers 403/429
/// when you push it — we back off and retry. Keep this in mind if a bulk "prefetch whole
/// library" mode is added later (space calls ~1.5s apart).
/// </summary>
public class SteamStoreClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://store.steampowered.com"),
        Timeout = TimeSpan.FromSeconds(30)
    };
    private static readonly int[] BackoffDelaysMs = { 5_000, 20_000 };

    /// <summary>
    /// Resolves a cleaned title to its Steam App ID. Null when Steam has no listing for it.
    /// Tries progressively looser search terms — Steam's search is too literal about
    /// punctuation ("Volkolak - The Will of Gods" returns 0 results while the store title
    /// "Volkolak: The Will of Gods" only matches the dash-free variant), so a folder-name
    /// dash can produce a false "NotOnSteam".
    /// </summary>
    public async Task<SteamSearchHit?> ResolveAppIdAsync(string title)
    {
        // Score every hit against the folder title rather than trusting Steam's first
        // result — "Curiosity" used to land on "Touhou: Scarlet Curiosity" because Steam
        // ranked it first. Stop as soon as a term yields a confident match; otherwise
        // keep the best hit across all terms (it gets flagged as doubtful in the UI).
        SteamSearchHit? best = null;
        var bestScore = -1;
        foreach (var term in BuildSearchTerms(title))
        {
            var hits = await SearchMultipleAsync(term, max: 10);
            var pick = PickBest(title, hits);
            if (pick is null)
                continue;
            var score = TitleMatcher.Score(title, pick.Name);
            if (score > bestScore)
            {
                best = pick;
                bestScore = score;
            }
            if (bestScore >= TitleMatcher.ConfidentScore)
                break;
        }
        return best;
    }

    /// <summary>Highest-scoring hit; ties keep Steam's order. Soundtracks, demos and
    /// "playtest" entries lose to the game itself. Null when there are no hits.</summary>
    public static SteamSearchHit? PickBest(string title, IReadOnlyList<SteamSearchHit> hits)
    {
        SteamSearchHit? best = null;
        var bestScore = int.MinValue;
        foreach (var hit in hits)
        {
            var score = TitleMatcher.Score(title, hit.Name);
            if (IsExtra(hit.Name) && !IsExtra(title))
                score -= 30;
            if (score > bestScore)
            {
                best = hit;
                bestScore = score;
            }
        }
        return best;
    }

    private static bool IsExtra(string name)
    {
        var n = TitleMatcher.Normalize(name);
        return n.EndsWith(" soundtrack") || n.EndsWith(" ost") || n.EndsWith(" demo") ||
               n.EndsWith(" playtest") || n.EndsWith(" artbook") || n.Contains(" dlc");
    }

    private static IEnumerable<string> BuildSearchTerms(string title)
    {
        // 1. The cleaned title, as-is (works for the vast majority of games).
        yield return title;

        // 2. Punctuation stripped — dashes/colons/commas become spaces.
        var stripped = StripPunctuation(title);
        if (stripped.Length > 0 &&
            !string.Equals(stripped, title, StringComparison.OrdinalIgnoreCase))
            yield return stripped;

        // 3. Last resort: the distinctive leading word. Game titles are unique enough
        //    that searching just "Volkolak" surfaces the right listing.
        var firstWord = stripped.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (firstWord is { Length: >= 5 } &&
            !string.Equals(firstWord, stripped, StringComparison.Ordinal))
            yield return firstWord;
    }

    private static string StripPunctuation(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Up to <paramref name="max"/> store-search hits for a term — the full "items" array,
    /// not just the first. For the manual "Fix Steam match" picker, where the user picks
    /// from the candidates. Empty list when Steam has no results.
    /// </summary>
    public async Task<List<SteamSearchHit>> SearchMultipleAsync(string term, int max = 8)
    {
        var path = $"/api/storesearch/?term={Uri.EscapeDataString(term)}&l=english&cc=us";
        using var response = await SendWithBackoffAsync(path);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        var hits = new List<SteamSearchHit>();
        if (doc.RootElement.TryGetProperty("items", out var items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (hits.Count >= max)
                    break;
                hits.Add(new SteamSearchHit(
                    item.GetProperty("id").GetInt32(),
                    item.TryGetProperty("name", out var name) ? name.GetString() ?? "" : ""));
            }
        }
        return hits;
    }

    /// <summary>
    /// Fetches store details for an App ID. Null when Steam says success=false (e.g. delisted).
    /// CAUTION: the top-level JSON key is NOT the requested appid — Steam keys the response
    /// by an internal ID (e.g. asked 3293260, key was 4811290). Read the first property.
    /// </summary>
    public async Task<SteamAppDetails?> GetAppDetailsAsync(int appId)
    {
        var path = $"/api/appdetails?appids={appId}&l=english";
        using var response = await SendWithBackoffAsync(path);
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        var entry = doc.RootElement.EnumerateObject().FirstOrDefault();
        if (entry.Value.ValueKind != JsonValueKind.Object ||
            !entry.Value.TryGetProperty("success", out var success) ||
            !success.GetBoolean() ||
            !entry.Value.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Object)
            return null;

        var name = data.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        var shortDescription = data.TryGetProperty("short_description", out var sd)
            ? sd.GetString() ?? ""
            : "";

        var screenshots = new List<string>();
        var screenshotThumbs = new List<string>();
        if (data.TryGetProperty("screenshots", out var shots) && shots.ValueKind == JsonValueKind.Array)
        {
            foreach (var shot in shots.EnumerateArray())
            {
                var full = shot.TryGetProperty("path_full", out var f) ? f.GetString() : null;
                if (string.IsNullOrWhiteSpace(full))
                    continue;
                var thumb = shot.TryGetProperty("path_thumbnail", out var t) ? t.GetString() : null;
                screenshots.Add(full!);
                // Small 600x338 thumb for the strip; fall back to the full-res URL
                // if a (rare) screenshot ships without a thumbnail.
                screenshotThumbs.Add(string.IsNullOrWhiteSpace(thumb) ? full! : thumb!);
            }
        }

        // Store cover for the art fallback: prefer the larger capsule, else the header banner.
        var cover = data.TryGetProperty("capsule_imagev5", out var c5) ? c5.GetString() : null;
        if (string.IsNullOrWhiteSpace(cover))
            cover = data.TryGetProperty("header_image", out var hi) ? hi.GetString() : null;

        return new SteamAppDetails(appId, name, shortDescription, screenshots, screenshotThumbs, cover ?? "",
            ParseExtras(data));
    }

    private static SteamExtras ParseExtras(JsonElement data)
    {
        var genres = new List<string>();
        if (data.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array)
        {
            foreach (var genre in g.EnumerateArray())
            {
                var desc = ReadString(genre, "description");
                if (!string.IsNullOrWhiteSpace(desc))
                    genres.Add(desc);
            }
        }

        string? releaseDate = null;
        if (data.TryGetProperty("release_date", out var rd) && rd.ValueKind == JsonValueKind.Object)
            releaseDate = ReadString(rd, "date");
        if (string.IsNullOrWhiteSpace(releaseDate))
            releaseDate = null;

        string? rating = null;
        string? notes = null;
        if (data.TryGetProperty("ratings", out var ratings) && ratings.ValueKind == JsonValueKind.Object)
        {
            if (ratings.TryGetProperty("esrb", out var esrb) && esrb.ValueKind == JsonValueKind.Object)
            {
                rating = EsrbLabel(ReadString(esrb, "rating"));
                if (rating is not null)
                    notes = ReadString(esrb, "descriptors");
            }
            if (rating is null && ratings.TryGetProperty("pegi", out var pegi) && pegi.ValueKind == JsonValueKind.Object &&
                int.TryParse(ReadString(pegi, "rating"), out var pegiAge))
            {
                rating = $"PEGI {pegiAge}";
                notes = ReadString(pegi, "descriptors");
            }
            // Many games only carry other boards (USK, Brazil's DEJUS, Steam Germany...).
            // Use the strictest numeric age among them; their descriptors are often not
            // in English, so they're skipped.
            if (rating is null)
            {
                var strictest = 0;
                foreach (var board in ratings.EnumerateObject())
                {
                    if (board.Value.ValueKind == JsonValueKind.Object &&
                        int.TryParse(ReadString(board.Value, "rating"), out var boardAge) &&
                        boardAge is > 0 and <= 21)
                        strictest = Math.Max(strictest, boardAge);
                }
                if (strictest > 0)
                    rating = $"Ages {strictest}+";
            }
        }
        if (rating is null && data.TryGetProperty("required_age", out var ra))
        {
            var age = ra.ValueKind switch
            {
                JsonValueKind.Number when ra.TryGetInt32(out var n) => n,
                JsonValueKind.String when int.TryParse(ra.GetString(), out var a) => a,
                _ => 0
            };
            if (age > 0)
                rating = $"Ages {age}+";
        }
        if (notes is not null)
        {
            // Steam sends descriptors as newline- or comma-separated text.
            notes = string.Join(", ", notes.Split(new[] { '\n', '\r', ',' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (notes.Length == 0)
                notes = null;
        }

        return new SteamExtras(genres, releaseDate, rating, notes, ParseStorageMb(data));
    }

    // "<strong>Storage:</strong> 20 GB available space" (also "Hard Drive:", "Hard Disk Space:")
    private static readonly System.Text.RegularExpressions.Regex StorageLine = new(
        @"(?:Storage|Hard\s*Drive|Hard\s*Disk(?:\s*Space)?|Disk\s*Space)\s*:\s*(?:</strong>)?\s*([\d.,]+)\s*(TB|GB|MB)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Install size from the PC system requirements (largest of minimum /
    /// recommended), in MB. Null when Steam doesn't list one.</summary>
    public static long? ParseStorageMb(JsonElement data)
    {
        if (!data.TryGetProperty("pc_requirements", out var req) || req.ValueKind != JsonValueKind.Object)
            return null;
        long? best = null;
        foreach (var level in new[] { "minimum", "recommended" })
        {
            var mb = ParseStorageMb(ReadString(req, level));
            if (mb is not null && (best is null || mb > best))
                best = mb;
        }
        return best;
    }

    public static long? ParseStorageMb(string? requirementsHtml)
    {
        if (string.IsNullOrEmpty(requirementsHtml))
            return null;
        var m = StorageLine.Match(requirementsHtml);
        if (!m.Success)
            return null;
        // "1,500 MB" is thousands; "1,5 GB" is a decimal comma.
        var raw = m.Groups[1].Value;
        raw = System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\d{1,3}(,\d{3})+$")
            ? raw.Replace(",", "")
            : raw.Replace(',', '.');
        if (!double.TryParse(raw,
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
            return null;
        var mb = m.Groups[2].Value.ToUpperInvariant() switch
        {
            "TB" => value * 1024 * 1024,
            "GB" => value * 1024,
            _ => value
        };
        return mb > 0 ? (long)Math.Round(mb) : null;
    }

    private static string? ReadString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? EsrbLabel(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "e" => "ESRB E · Everyone",
        "e10" => "ESRB E10+ · Everyone 10+",
        "t" => "ESRB T · Teen",
        "m" => "ESRB M · Mature 17+",
        "ao" => "ESRB AO · Adults only",
        _ => null // "rp" (rating pending) or unknown — fall through to PEGI / age gate
    };

    /// <summary>
    /// GET that backs off (5s, then 20s) on 403/429 — Steam's rate-limit answers —
    /// before giving up. On success the caller owns the response.
    /// </summary>
    private static async Task<HttpResponseMessage> SendWithBackoffAsync(string path)
    {
        HttpResponseMessage? response = null;
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                response?.Dispose();
                response = await Http.GetAsync(path);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                {
                    if (attempt >= BackoffDelaysMs.Length)
                        break; // retries exhausted — fall through to throw below
                    await Task.Delay(BackoffDelaysMs[attempt]);
                    continue;
                }
                response.EnsureSuccessStatusCode();
                return response; // caller owns it now
            }
        }
        catch
        {
            response?.Dispose();
            throw;
        }
        response.EnsureSuccessStatusCode();
        return response;
    }
}

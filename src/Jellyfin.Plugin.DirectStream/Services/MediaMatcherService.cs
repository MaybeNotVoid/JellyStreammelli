using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.DirectStream.Models;

namespace Jellyfin.Plugin.DirectStream.Services;

/// <summary>
/// Deterministic matcher linking SeerrFin modal metadata (TMDB ID / Title / Year / Type)
/// to VibraVid search results, with optional SUB ITA priority for anime titles.
/// </summary>
public sealed partial class MediaMatcherService
{
    private const double MinAcceptScore = 0.65;

    [GeneratedRegex(@"(\s*[\(\[]\s*(sub[\s\-]?ita|ita|dub[\s\-]?ita|jap|jpn|eng)\s*[\)\]]\s*)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex TrailingLanguageTagRegex();

    public MatchResponseDto Match(MatchRequestDto request, IReadOnlyList<SearchResultItem> candidates) =>
        Match(request, candidates, preferAnimeSubIta: true);

    public MatchResponseDto Match(
        MatchRequestDto request,
        IReadOnlyList<SearchResultItem> candidates,
        bool preferAnimeSubIta)
    {
        if (candidates.Count == 0 || string.IsNullOrWhiteSpace(request.Title))
        {
            return new MatchResponseDto { Available = false };
        }

        var targetType = NormalizeType(request.MediaType);
        var targetTmdb = (request.TmdbId ?? string.Empty).Trim();
        var targetYear = ParseYear(request.Year);
        var normalizedTargets = BuildNormalizedTitles(request.Title, request.OriginalTitle);

        var scored = new List<(SearchResultItem Item, double BaseScore, double FinalScore)>(candidates.Count);
        foreach (var item in candidates)
        {
            var baseScore = ScoreCandidate(item, targetType, targetTmdb, targetYear, normalizedTargets);
            if (baseScore >= MinAcceptScore)
            {
                scored.Add((item, baseScore, baseScore));
            }
        }

        if (scored.Count == 0)
        {
            return new MatchResponseDto { Available = false };
        }

        var hasStrongAnimeSubIta = preferAnimeSubIta && scored.Any(x => x.Item.IsAnime && !x.Item.IsDub && x.BaseScore >= 0.78);
        if (hasStrongAnimeSubIta)
        {
            for (var i = 0; i < scored.Count; i++)
            {
                var entry = scored[i];
                var adjusted = entry.BaseScore;
                if (entry.Item.IsAnime && !entry.Item.IsDub)
                {
                    adjusted += 0.25;
                }
                else if (entry.Item.IsDub)
                {
                    adjusted -= 0.12;
                }

                scored[i] = (entry.Item, entry.BaseScore, adjusted);
            }
        }

        scored.Sort((a, b) => b.FinalScore.CompareTo(a.FinalScore));
        var best = scored[0];

        return new MatchResponseDto
        {
            Available = true,
            Confidence = Math.Round(Math.Clamp(best.BaseScore, 0.0, 1.0), 3),
            BestMatch = best.Item,
            Alternatives = scored.Skip(1).Take(7).Select(x => x.Item).ToArray()
        };
    }

    private static double ScoreCandidate(
        SearchResultItem item,
        string targetType,
        string targetTmdb,
        int? targetYear,
        IReadOnlyList<string> normalizedTargets)
    {
        var itemType = NormalizeType(item.MediaType);
        if (itemType != targetType)
        {
            return 0.0;
        }

        if (!string.IsNullOrEmpty(targetTmdb)
            && !string.IsNullOrWhiteSpace(item.TmdbId)
            && string.Equals(targetTmdb, item.TmdbId.Trim(), StringComparison.Ordinal))
        {
            return 1.0;
        }

        var cleanItemTitle = TrailingLanguageTagRegex().Replace(item.Title ?? string.Empty, string.Empty).Trim();
        var itemNorm = NormalizeTitle(cleanItemTitle);
        if (string.IsNullOrEmpty(itemNorm))
        {
            return 0.0;
        }

        double bestTitleScore = 0.0;
        foreach (var target in normalizedTargets)
        {
            bestTitleScore = Math.Max(bestTitleScore, ComputeTitleSimilarity(target, itemNorm));
        }

        if (bestTitleScore < 0.55)
        {
            return 0.0;
        }

        var itemYear = ParseYear(item.Year);
        double yearAdjustment = 0.0;
        if (targetYear.HasValue && itemYear.HasValue)
        {
            var diff = Math.Abs(targetYear.Value - itemYear.Value);
            yearAdjustment = diff switch
            {
                0 => 0.12,
                1 => 0.04,
                <= 2 => -0.10,
                _ => -0.35
            };
        }

        return Math.Clamp(bestTitleScore * 0.88 + yearAdjustment, 0.0, 0.99);
    }

    private static double ComputeTitleSimilarity(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1.0;
        }

        var tokensA = a.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tokensB = b.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokensA.Length == 0 || tokensB.Length == 0)
        {
            return 0.0;
        }

        var setA = new HashSet<string>(tokensA, StringComparer.Ordinal);
        var setB = new HashSet<string>(tokensB, StringComparer.Ordinal);
        var intersection = setA.Count(setB.Contains);
        var union = setA.Count + setB.Count - intersection;
        var jaccard = union > 0 ? (double)intersection / union : 0.0;

        var distance = LevenshteinDistance(a, b);
        var maxLen = Math.Max(a.Length, b.Length);
        var editSim = maxLen > 0 ? 1.0 - ((double)distance / maxLen) : 0.0;

        return Math.Max(jaccard, editSim);
    }

    private static IReadOnlyList<string> BuildNormalizedTitles(string primary, string? original)
    {
        var list = new List<string>(2);
        var p = NormalizeTitle(TrailingLanguageTagRegex().Replace(primary ?? string.Empty, string.Empty));
        if (!string.IsNullOrEmpty(p))
        {
            list.Add(p);
        }

        if (!string.IsNullOrWhiteSpace(original))
        {
            var o = NormalizeTitle(TrailingLanguageTagRegex().Replace(original, string.Empty));
            if (!string.IsNullOrEmpty(o) && !list.Contains(o, StringComparer.Ordinal))
            {
                list.Add(o);
            }
        }

        return list;
    }

    public static string NormalizeTitle(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;

        foreach (var ch in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                sb.Append(' ');
                lastWasSpace = true;
            }
        }

        return sb.ToString().Trim();
    }

    private static string NormalizeType(string? raw)
    {
        var lower = (raw ?? "movie").Trim().ToLowerInvariant();
        return lower is "tv" or "series" or "show" ? "tv" : "movie";
    }

    private static int? ParseYear(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var s = raw.Trim();
        return s.Length >= 4 && int.TryParse(s[..4], out var y) ? y : null;
    }

    private static int LevenshteinDistance(string s, string t)
    {
        var n = s.Length;
        var m = t.Length;
        var prev = new int[m + 1];
        var curr = new int[m + 1];

        for (var j = 0; j <= m; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= n; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= m; j++)
            {
                var cost = s[i - 1] == t[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[m];
    }
}

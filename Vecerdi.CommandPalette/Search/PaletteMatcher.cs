using System;
using System.Buffers;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The palette's one matcher (#680). The query's letters must appear in the text in order, each one starting a word
/// or continuing a run of matched letters; from <see cref="StrayLettersFrom"/> letters on, a letter may also sit
/// alone inside a word, at a low score. So <c>rs</c> finds "Reload Scene" by its initials and nothing that merely
/// contains an r and an s, while <c>navmgr</c> still finds "NavigationManager".
/// </summary>
public static class PaletteMatcher {
    /// <summary>A letter right after the previous matched letter.</summary>
    public const int RunScore = 110;

    /// <summary>A letter that starts a word.</summary>
    public const int WordStartScore = 100;

    /// <summary>A letter alone inside a word.</summary>
    public const int StrayScore = 10;

    /// <summary>Added when the text begins with the query.</summary>
    public const int PrefixBonus = 80;

    /// <summary>Added on top of <see cref="PrefixBonus"/> when the query is the whole text.</summary>
    public const int WholeTextBonus = 40;

    /// <summary>The query length from which stray letters are allowed.</summary>
    public const int StrayLettersFrom = 4;

    // Each letter of the text the query doesn't account for costs a point, up to a cap, so of two texts matched
    // equally well the one closer to the query in length comes first ("Console" before "Constant Force" for "cons").
    private const int UnmatchedLetterCap = 20;
    private const int FirstLetterDistanceCost = 4;
    private const int FirstLetterDistanceCap = 5;
    private const int None = int.MinValue / 2;

    /// <summary>
    /// The query as the matcher compares it: lower case, without white space. Normalize once per query, not per text.
    /// </summary>
    public static string Normalize(string query) {
        Span<char> buffer = query.Length <= 128 ? stackalloc char[query.Length] : new char[query.Length];
        var length = 0;
        foreach (var c in query) {
            if (!char.IsWhiteSpace(c)) buffer[length++] = char.ToLowerInvariant(c);
        }

        return new string(buffer[..length]);
    }

    /// <summary>
    /// Match a <see cref="Normalize">normalized</see> query against <paramref name="text"/>. Returns false when it
    /// doesn't match; an empty query matches everything with a score of zero.
    /// </summary>
    /// <param name="positions">Receives the index in <paramref name="text"/> of each matched letter, when given a span as long as the query.</param>
    public static bool TryMatch(string normalizedQuery, string text, out int score, Span<int> positions = default) {
        score = 0;
        var queryLength = normalizedQuery.Length;
        var textLength = text.Length;
        if (queryLength == 0) return true;
        if (queryLength > textLength || !ContainsInOrder(normalizedQuery, text)) return false;

        var allowStray = queryLength >= StrayLettersFrom;

        // atLetter[q, i]: the best score with query letter q matched at text index i.
        // upTo[q, i]: the best score with query letters 0..q matched within text[0..i].
        var cells = queryLength * textLength;
        var atLetter = ArrayPool<int>.Shared.Rent(cells);
        var upTo = ArrayPool<int>.Shared.Rent(cells);
        // How atLetter[q, i] was reached: true when letter q - 1 sits at i - 1 (a run), false when it sits further left.
        var viaRun = ArrayPool<bool>.Shared.Rent(cells);

        try {
            for (var q = 0; q < queryLength; q++) {
                var letter = normalizedQuery[q];
                var row = q * textLength;
                var previousRow = row - textLength;

                for (var i = 0; i < textLength; i++) {
                    var best = None;
                    var run = false;

                    if (i >= q && char.ToLowerInvariant(text[i]) == letter) {
                        var alone = IsWordStart(text, i) ? WordStartScore : allowStray ? StrayScore : None;
                        if (q == 0) {
                            if (alone != None) best = alone - FirstLetterDistanceCost * Math.Min(i, FirstLetterDistanceCap);
                        } else if (i > 0) {
                            var before = upTo[previousRow + i - 1];
                            if (before != None && alone != None) best = before + alone;

                            var adjacent = atLetter[previousRow + i - 1];
                            if (adjacent != None && adjacent + RunScore > best) {
                                best = adjacent + RunScore;
                                run = true;
                            }
                        }
                    }

                    atLetter[row + i] = best;
                    viaRun[row + i] = run;
                    upTo[row + i] = i > 0 && upTo[row + i - 1] >= best ? upTo[row + i - 1] : best;
                }
            }

            var lastRow = (queryLength - 1) * textLength;
            score = upTo[lastRow + textLength - 1];
            if (score == None) {
                score = 0;
                return false;
            }

            // Walk back from the leftmost end position that reaches the best score.
            var end = 0;
            while (atLetter[lastRow + end] != score) end++;

            var startsWithQuery = true;
            for (int q = queryLength - 1, i = end; q >= 0; q--) {
                if (positions.Length > q) positions[q] = i;
                if (i != q) startsWithQuery = false;
                if (q == 0) break;

                if (viaRun[q * textLength + i]) {
                    i--;
                } else {
                    // The previous letter sits at the leftmost place that gives the best score up to i - 1.
                    var wanted = upTo[(q - 1) * textLength + i - 1];
                    var j = 0;
                    while (atLetter[(q - 1) * textLength + j] != wanted) j++;
                    i = j;
                }
            }

            if (startsWithQuery) score += queryLength == textLength ? PrefixBonus + WholeTextBonus : PrefixBonus;
            score -= Math.Min(textLength - queryLength, UnmatchedLetterCap);
            return true;
        } finally {
            ArrayPool<int>.Shared.Return(atLetter);
            ArrayPool<int>.Shared.Return(upTo);
            ArrayPool<bool>.Shared.Return(viaRun);
        }
    }

    private static bool ContainsInOrder(string normalizedQuery, string text) {
        var q = 0;
        foreach (var c in text) {
            if (char.ToLowerInvariant(c) == normalizedQuery[q] && ++q == normalizedQuery.Length) return true;
        }

        return false;
    }

    /// <summary>The first letter, a letter after a separator, a capital after a lower-case letter, or a digit after a letter.</summary>
    private static bool IsWordStart(string text, int index) {
        if (index == 0) return true;

        var current = text[index];
        var previous = text[index - 1];
        if (!char.IsLetterOrDigit(previous)) return char.IsLetterOrDigit(current);
        if (char.IsUpper(current) && char.IsLower(previous)) return true;
        return char.IsDigit(current) && char.IsLetter(previous);
    }
}

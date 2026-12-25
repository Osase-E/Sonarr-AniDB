using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.IndexerSearch
{
    // When a search title finds nothing, a shorter one often does: releases drop subtitles such as
    // "~Until ...~" or "The Animation". The episode number is sent separately, so only the title shrinks.
    public static class SearchTitleShortener
    {
        public const int MinimumWords = 2;

        private static readonly Regex WordCharacterRegex = new(@"[\p{L}\p{N}]", RegexOptions.Compiled);

        // Keeps the first half of the title's words (rounded up), never fewer than MinimumWords.
        public static string Shorten(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

            // Trailing punctuation-only tokens ("~", "-", ":") don't count as words
            TrimPunctuation(words);

            if (words.Count <= MinimumWords)
            {
                return null;
            }

            var keep = Math.Max(MinimumWords, (words.Count + 1) / 2);
            words = words.Take(keep).ToList();
            TrimPunctuation(words);

            return words.Count >= MinimumWords ? string.Join(" ", words).TrimEnd(':', '-', '~', ',') : null;
        }

        private static void TrimPunctuation(List<string> words)
        {
            // Punctuation-only words and words opening a cut-off subtitle ("~A", "(The") make poor search terms
            while (words.Count > 0 && (!WordCharacterRegex.IsMatch(words[^1]) || "~([".Contains(words[^1][0])))
            {
                words.RemoveAt(words.Count - 1);
            }
        }
    }
}

using System;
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

        public static string DropLastWord(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return null;
            }

            var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

            // Trailing punctuation-only tokens ("~", "-", ":") don't count as words
            while (words.Count > 0 && !WordCharacterRegex.IsMatch(words[^1]))
            {
                words.RemoveAt(words.Count - 1);
            }

            if (words.Count <= MinimumWords)
            {
                return null;
            }

            words.RemoveAt(words.Count - 1);

            while (words.Count > 0 && !WordCharacterRegex.IsMatch(words[^1]))
            {
                words.RemoveAt(words.Count - 1);
            }

            return words.Count >= MinimumWords ? string.Join(" ", words).TrimEnd(':', '-', '~', ',') : null;
        }
    }
}

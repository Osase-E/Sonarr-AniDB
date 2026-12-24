using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.DataAugmentation.Scene;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAnimeTitleMatcher
    {
        Series FindSeries(string title);
    }

    // Romaji is spelled inconsistently between release groups and metadata sources
    // ("wo"/"o", "Shimaasu"/"Shimasu", "Kou"/"Ko"), so exact title matching misses many anime releases.
    // This compares titles with those differences removed, as a last resort before a release is unknown.
    public class AnimeTitleMatcher : IAnimeTitleMatcher
    {
        private const int MinimumLength = 8;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
        private static readonly Regex RepeatedVowels = new Regex("([aeiou])\\1+", RegexOptions.Compiled);

        private readonly ISeriesService _seriesService;
        private readonly ISceneMappingService _sceneMappingService;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        private Dictionary<string, HashSet<int>> _seriesIdsByTitle;
        private DateTime _builtAt;

        public AnimeTitleMatcher(ISeriesService seriesService, ISceneMappingService sceneMappingService, Logger logger)
        {
            _seriesService = seriesService;
            _sceneMappingService = sceneMappingService;
            _logger = logger;
        }

        public static string Normalize(string title)
        {
            var clean = title.CleanSeriesTitle();

            if (clean.IsNullOrWhiteSpace())
            {
                return clean;
            }

            clean = clean.Replace("wo", "o").Replace("ou", "o");

            return RepeatedVowels.Replace(clean, "$1");
        }

        public static bool Matches(string releaseTitle, string seriesTitle)
        {
            var release = Normalize(releaseTitle);
            var series = Normalize(seriesTitle);

            return series.IsNotNullOrWhiteSpace() && series.Length >= MinimumLength && release == series;
        }

        public Series FindSeries(string title)
        {
            var normalized = Normalize(title);

            if (normalized.IsNullOrWhiteSpace() || normalized.Length < MinimumLength)
            {
                return null;
            }

            var index = GetIndex();

            if (!index.TryGetValue(normalized, out var seriesIds) || seriesIds.Count != 1)
            {
                return null;
            }

            var series = _seriesService.GetSeries(seriesIds.First());

            _logger.Debug("Matched '{0}' to anime series {1} ignoring romaji spelling differences", title, series);

            return series;
        }

        private Dictionary<string, HashSet<int>> GetIndex()
        {
            lock (_lock)
            {
                if (_seriesIdsByTitle != null && DateTime.UtcNow - _builtAt < CacheDuration)
                {
                    return _seriesIdsByTitle;
                }

                var index = new Dictionary<string, HashSet<int>>();

                void Add(string title, int seriesId)
                {
                    var normalized = Normalize(title ?? string.Empty);

                    if (normalized.IsNullOrWhiteSpace() || normalized.Length < MinimumLength)
                    {
                        return;
                    }

                    if (!index.TryGetValue(normalized, out var ids))
                    {
                        ids = new HashSet<int>();
                        index[normalized] = ids;
                    }

                    ids.Add(seriesId);
                }

                foreach (var series in _seriesService.GetAllSeries().Where(s => s.SeriesType == SeriesTypes.Anime))
                {
                    Add(series.Title, series.Id);

                    foreach (var mapping in _sceneMappingService.FindByTvdbId(series.TvdbId) ?? new List<SceneMapping>())
                    {
                        Add(mapping.Title, series.Id);
                    }
                }

                _seriesIdsByTitle = index;
                _builtAt = DateTime.UtcNow;

                return index;
            }
        }
    }
}

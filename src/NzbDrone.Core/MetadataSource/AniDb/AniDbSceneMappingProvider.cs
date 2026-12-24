using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.DataAugmentation.Scene;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    // Adds AniDB's alternate titles (romaji, English, synonyms) for series that came from AniDB, and for
    // TheTVDB anime that Anime-Lists maps to AniDB, so they're used when searching indexers and matching release names.
    public class AniDbSceneMappingProvider : ISceneMappingProvider
    {
        private const int MaxTitlesPerSeries = 8;

        // Each title is also searched for, so keep it low for series that already have TheTVDB titles
        private const int MaxTitlesPerTvdbSeries = 3;

        // Japanese-script titles are only used to recognise releases named in Japanese; they search
        // with the series title so they add no indexer queries
        private const int MaxJapaneseTitles = 2;
        private static readonly string[] Types = { "main", "official", "syn", "synonym" };
        private static readonly string[] Languages = { "x-jat", "en" };
        private static readonly string[] JapaneseTypes = { "official", "main", "syn", "synonym" };

        private readonly ISeriesService _seriesService;
        private readonly IAniDbTitleService _titleService;
        private readonly IAniDbTvdbMappingService _tvdbMappingService;
        private readonly ISceneMappingRepository _sceneMappingRepository;
        private readonly Logger _logger;

        public AniDbSceneMappingProvider(ISeriesService seriesService,
                                         IAniDbTitleService titleService,
                                         IAniDbTvdbMappingService tvdbMappingService,
                                         ISceneMappingRepository sceneMappingRepository,
                                         Logger logger)
        {
            _seriesService = seriesService;
            _titleService = titleService;
            _tvdbMappingService = tvdbMappingService;
            _sceneMappingRepository = sceneMappingRepository;
            _logger = logger;
        }

        public List<SceneMapping> GetSceneMappings()
        {
            var allSeries = _seriesService.GetAllSeries();
            var mappings = new List<SceneMapping>();

            foreach (var series in allSeries)
            {
                try
                {
                    if (AniDbIds.IsAniDbSeriesId(series.TvdbId))
                    {
                        mappings.AddRange(GetMappings(series, _titleService.GetTitles(AniDbIds.ToAid(series.TvdbId))));
                    }
                    else if (series.SeriesType == SeriesTypes.Anime)
                    {
                        var titles = _tvdbMappingService.GetAniDbIds(series.TvdbId).SelectMany(aid => _titleService.GetTitles(aid));

                        mappings.AddRange(GetMappings(series, titles, MaxTitlesPerTvdbSeries));
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to load AniDB titles for {0}", series);
                }
            }

            // A title that points at more than one series makes releases with it ambiguous and rejected,
            // so leave out any that another series (in the library or in other scene mappings) already uses
            var otherSeriesTitles = allSeries.Select(s => (Title: s.CleanTitle ?? s.Title.CleanSeriesTitle(), s.TvdbId))
                .Concat(_sceneMappingRepository.All()
                    .Where(m => m.Type != nameof(AniDbSceneMappingProvider))
                    .Select(m => (Title: m.ParseTerm ?? m.Title.CleanSeriesTitle(), m.TvdbId)))
                .ToLookup(t => t.Title, t => t.TvdbId);

            return RemoveConflicts(mappings, otherSeriesTitles);
        }

        public static List<SceneMapping> RemoveConflicts(List<SceneMapping> mappings, ILookup<string, int> otherSeriesTitles)
        {
            var tvdbIdsByTitle = mappings.ToLookup(m => m.Title.CleanSeriesTitle(), m => m.TvdbId);

            return mappings
                .Where(m =>
                {
                    var clean = m.Title.CleanSeriesTitle();

                    return tvdbIdsByTitle[clean].Distinct().Count() == 1 &&
                           otherSeriesTitles[clean].All(id => id == m.TvdbId);
                })
                .ToList();
        }

        public static List<SceneMapping> GetMappings(Series series, IEnumerable<AniDbTitle> titles, int maxTitles = MaxTitlesPerSeries)
        {
            var idPrefix = AniDbIds.IsAniDbSeriesId(series.TvdbId) ? $"anidb-{AniDbIds.ToAid(series.TvdbId)}" : $"anidb-tvdb-{series.TvdbId}";
            var seen = new HashSet<string> { series.CleanTitle ?? series.Title.CleanSeriesTitle() };
            var titleList = titles.ToList();

            bool IsNew(AniDbTitle t)
            {
                var clean = t.Title.CleanSeriesTitle();

                return clean.IsNotNullOrWhiteSpace() && seen.Add(clean);
            }

            var latin = titleList
                .Where(t => Types.Contains(t.Type) && Languages.Contains(t.Language) && t.Title.Length >= 4)
                .OrderBy(t => Array.IndexOf(Types, t.Type))
                .ThenBy(t => Array.IndexOf(Languages, t.Language))
                .Where(IsNew)
                .Take(maxTitles)
                .Select(t => ToMapping(series, idPrefix, t, t.Title))
                .ToList();

            var japanese = titleList
                .Where(t => t.Language == "ja" && JapaneseTypes.Contains(t.Type) && t.Title.Length >= 3)
                .OrderBy(t => Array.IndexOf(JapaneseTypes, t.Type))
                .Where(IsNew)
                .Take(MaxJapaneseTitles)
                .Select(t => ToMapping(series, idPrefix, t, series.Title));

            return latin.Concat(japanese).ToList();
        }

        private static SceneMapping ToMapping(Series series, string idPrefix, AniDbTitle title, string searchTerm)
        {
            return new SceneMapping
            {
                MappingId = $"{idPrefix}-{title.Title.CleanSeriesTitle()}",
                Title = title.Title,
                SearchTerm = searchTerm,
                TvdbId = series.TvdbId,
                SeasonNumber = -1,
                SceneSeasonNumber = -1,
                Comment = "AniDB"
            };
        }
    }
}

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
    // Adds AniDB's alternate titles (romaji, English, synonyms) for series that came from AniDB,
    // so they're used when searching indexers and when matching release names.
    public class AniDbSceneMappingProvider : ISceneMappingProvider
    {
        private const int MaxTitlesPerSeries = 8;
        private static readonly string[] Types = { "main", "official", "syn", "synonym" };
        private static readonly string[] Languages = { "x-jat", "en" };

        private readonly ISeriesService _seriesService;
        private readonly IAniDbTitleService _titleService;
        private readonly Logger _logger;

        public AniDbSceneMappingProvider(ISeriesService seriesService, IAniDbTitleService titleService, Logger logger)
        {
            _seriesService = seriesService;
            _titleService = titleService;
            _logger = logger;
        }

        public List<SceneMapping> GetSceneMappings()
        {
            var aniDbSeries = _seriesService.GetAllSeries().Where(s => AniDbIds.IsAniDbSeriesId(s.TvdbId)).ToList();

            if (!aniDbSeries.Any())
            {
                return new List<SceneMapping>();
            }

            var mappings = new List<SceneMapping>();

            foreach (var series in aniDbSeries)
            {
                var aid = AniDbIds.ToAid(series.TvdbId);

                try
                {
                    mappings.AddRange(GetMappings(series, _titleService.GetTitles(aid)));
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to load AniDB titles for {0}", series);
                }
            }

            return mappings;
        }

        public static List<SceneMapping> GetMappings(Series series, IEnumerable<AniDbTitle> titles)
        {
            var aid = AniDbIds.ToAid(series.TvdbId);
            var seen = new HashSet<string> { series.CleanTitle ?? series.Title.CleanSeriesTitle() };

            return titles
                .Where(t => Types.Contains(t.Type) && Languages.Contains(t.Language) && t.Title.Length >= 4)
                .OrderBy(t => Array.IndexOf(Types, t.Type))
                .ThenBy(t => Array.IndexOf(Languages, t.Language))
                .Where(t =>
                {
                    var clean = t.Title.CleanSeriesTitle();

                    return clean.IsNotNullOrWhiteSpace() && seen.Add(clean);
                })
                .Take(MaxTitlesPerSeries)
                .Select(t => new SceneMapping
                {
                    MappingId = $"anidb-{aid}-{t.Title.CleanSeriesTitle()}",
                    Title = t.Title,
                    SearchTerm = t.Title,
                    TvdbId = series.TvdbId,
                    SeasonNumber = -1,
                    SceneSeasonNumber = -1,
                    Comment = "AniDB"
                })
                .ToList();
        }
    }
}

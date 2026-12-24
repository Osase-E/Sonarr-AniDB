using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource
{
    // Sends metadata requests to SkyHook (TheTVDB) and falls back to AniDB for anime that TheTVDB doesn't have.
    // AniDB series are identified by negative TvdbIds, see AniDbIds.
    public class MetadataSourceRouter : IProvideSeriesInfo, ISearchForNewSeries
    {
        private static readonly string[] AniDbPrefixes = { "anidb:", "anidbid:" };
        private static readonly string[] OtherIdPrefixes = { "tvdb:", "tvdbid:", "imdb:", "tmdb:", "anilist:", "mal:" };

        private readonly ISkyHookProxy _skyHookProxy;
        private readonly IAniDbProxy _aniDbProxy;
        private readonly IConfigService _configService;
        private readonly ISeriesService _seriesService;
        private readonly IAniDbTvdbMappingService _tvdbMappingService;
        private readonly Logger _logger;

        public MetadataSourceRouter(ISkyHookProxy skyHookProxy,
                                    IAniDbProxy aniDbProxy,
                                    IConfigService configService,
                                    ISeriesService seriesService,
                                    IAniDbTvdbMappingService tvdbMappingService,
                                    Logger logger)
        {
            _skyHookProxy = skyHookProxy;
            _aniDbProxy = aniDbProxy;
            _configService = configService;
            _seriesService = seriesService;
            _tvdbMappingService = tvdbMappingService;
            _logger = logger;
        }

        public Tuple<Series, List<Episode>> GetSeriesInfo(int tvdbSeriesId, Language language, string seasonType)
        {
            if (AniDbIds.IsAniDbSeriesId(tvdbSeriesId))
            {
                // Series that were already added keep refreshing from AniDB even if the fallback is later disabled
                return _aniDbProxy.GetSeriesInfo(AniDbIds.ToAid(tvdbSeriesId), language);
            }

            return _skyHookProxy.GetSeriesInfo(tvdbSeriesId, language, seasonType);
        }

        public List<Series> SearchForNewSeries(string title, Language language)
        {
            var aniDbId = ParseAniDbId(title);

            if (aniDbId.HasValue)
            {
                return SearchAniDbById(aniDbId.Value, language);
            }

            if (title.IsNotNullOrWhiteSpace() && AniDbPrefixes.Any(p => title.Trim().StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                return new List<Series>();
            }

            if (!_configService.AniDbEnabled)
            {
                return _skyHookProxy.SearchForNewSeries(title, language);
            }

            if (_configService.AniDbOnly)
            {
                return SearchAniDb(title, language);
            }

            List<Series> results;

            try
            {
                results = _skyHookProxy.SearchForNewSeries(title, language);
            }
            catch (SkyHookException ex)
            {
                _logger.Warn(ex, "TheTVDB search failed, trying AniDB");

                var fallback = SearchAniDb(title, language);

                if (fallback.Any())
                {
                    return fallback;
                }

                throw;
            }

            if (results.Any() && !_configService.AniDbAlwaysSearch)
            {
                return results;
            }

            // Searches by id prefix (tvdb:, imdb:, etc) are TheTVDB specific
            if (OtherIdPrefixes.Any(p => title.Trim().StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                return results;
            }

            return results.Concat(SearchAniDb(title, language)).ToList();
        }

        public List<Series> SearchForNewSeriesByImdbId(string imdbId, Language language)
        {
            return _skyHookProxy.SearchForNewSeriesByImdbId(imdbId, language);
        }

        public List<Series> SearchForNewSeriesByAniListId(int aniListId, Language language)
        {
            return _skyHookProxy.SearchForNewSeriesByAniListId(aniListId, language);
        }

        public List<Series> SearchForNewSeriesByTmdbId(int tmdbId, Language language)
        {
            return _skyHookProxy.SearchForNewSeriesByTmdbId(tmdbId, language);
        }

        public List<Series> SearchForNewSeriesByMyAnimeListId(int malId, Language language)
        {
            return _skyHookProxy.SearchForNewSeriesByMyAnimeListId(malId, language);
        }

        public static int? ParseAniDbId(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var trimmed = title.Trim();

            foreach (var prefix in AniDbPrefixes)
            {
                if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(trimmed.Substring(prefix.Length).Trim(), out var aid) &&
                    aid > 0)
                {
                    return aid;
                }
            }

            return null;
        }

        private List<Series> SearchAniDbById(int aid, Language language)
        {
            var existing = FindExisting(AniDbIds.ToSeriesId(aid));

            if (existing != null)
            {
                return new List<Series> { existing };
            }

            try
            {
                return new List<Series> { _aniDbProxy.GetSeriesInfo(aid, language).Item1 };
            }
            catch (SeriesNotFoundException)
            {
                return new List<Series>();
            }
            catch (AniDbException ex)
            {
                throw new SkyHookException("AniDB lookup for {0} failed. {1}", ex, aid, ex.Message);
            }
        }

        // An AniDB series is already in the library if it was added from AniDB, or if Anime-Lists maps it
        // to a TheTVDB series that was added, so it shows as added and isn't added (and downloaded) twice.
        private Series FindExisting(int tvdbId)
        {
            var existing = _seriesService.FindByTvdbId(tvdbId);

            if (existing != null || !AniDbIds.IsAniDbSeriesId(tvdbId))
            {
                return existing;
            }

            var mappedTvdbId = _tvdbMappingService.GetTvdbId(AniDbIds.ToAid(tvdbId));

            return mappedTvdbId.HasValue ? _seriesService.FindByTvdbId(mappedTvdbId.Value) : null;
        }

        private List<Series> SearchAniDb(string title, Language language)
        {
            try
            {
                // Several AniDB entries (e.g. seasons) can map to the same series in the library, show it once
                return _aniDbProxy.SearchForNewSeries(title, language)
                    .Select(s => FindExisting(s.TvdbId) ?? s)
                    .GroupBy(s => s.TvdbId)
                    .Select(g => g.First())
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "AniDB search for '{0}' failed", title);

                return new List<Series>();
            }
        }
    }
}

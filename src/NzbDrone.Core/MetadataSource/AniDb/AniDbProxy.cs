using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbProxy
    {
        bool IsConfigured { get; }
        Tuple<Series, List<Episode>> GetSeriesInfo(int aid, Language language);
        List<Series> SearchForNewSeries(string title, Language language);
    }

    public class AniDbProxy : IAniDbProxy
    {
        public const string ApiUrl = "http://api.anidb.net:9001/httpapi";

        private const int SearchLimit = 20;
        private const int EnrichedSearchResults = 1;

        // AniDB bans an IP (shared with any other AniDB tool on the network, e.g. Shoko) that sends
        // bursts of requests, even when they are spaced two seconds apart. Stay well below that.
        private const double RateLimitSeconds = 5;
        private const int MaxRequestsPerHour = 40;
        private static readonly TimeSpan CacheMaxAge = TimeSpan.FromHours(24);
        private static readonly TimeSpan BanBackoff = TimeSpan.FromHours(24);

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IAniDbTitleService _titleService;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly Logger _logger;

        private readonly Queue<DateTime> _recentRequests = new Queue<DateTime>();
        private readonly object _requestLock = new object();
        private DateTime? _bannedUntil;

        public AniDbProxy(IHttpClient httpClient,
                          IConfigService configService,
                          IAniDbTitleService titleService,
                          IDiskProvider diskProvider,
                          IAppFolderInfo appFolderInfo,
                          Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _titleService = titleService;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _logger = logger;
        }

        public bool IsConfigured => _configService.AniDbClientName.IsNotNullOrWhiteSpace() && _configService.AniDbClientVersion > 0;

        public Tuple<Series, List<Episode>> GetSeriesInfo(int aid, Language language)
        {
            var document = GetAnimeDocument(aid, allowNetwork: true);

            if (document == null)
            {
                throw new SeriesNotFoundException(AniDbIds.ToSeriesId(aid), "Anime with AniDB id {0} was not found", aid);
            }

            return AniDbParser.ParseAnime(document, language, DateTime.UtcNow);
        }

        public List<Series> SearchForNewSeries(string title, Language language)
        {
            var groups = _titleService.Search(title, SearchLimit);
            var results = new List<Series>();
            var enriched = 0;

            foreach (var group in groups)
            {
                Series series = null;

                // Load full details (poster, overview, year) for the best matches only, the rest come from the title list
                if (IsConfigured)
                {
                    var allowNetwork = enriched < EnrichedSearchResults;

                    try
                    {
                        var document = GetAnimeDocument(group.Key, allowNetwork);

                        if (document != null)
                        {
                            series = AniDbParser.ParseAnime(document, language, DateTime.UtcNow).Item1;
                            enriched++;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Unable to load AniDB details for {0}", group.Key);
                    }
                }

                results.Add(series ?? AniDbParser.MapSearchResult(group.Key, group, language));
            }

            return results;
        }

        private XDocument GetAnimeDocument(int aid, bool allowNetwork)
        {
            var cachePath = Path.Combine(_appFolderInfo.GetAppDataPath(), "AniDB", "anime", $"{aid}.xml");
            var cacheExists = _diskProvider.FileExists(cachePath);

            if (cacheExists && DateTime.UtcNow - _diskProvider.FileGetLastWrite(cachePath) < CacheMaxAge)
            {
                return LoadCached(cachePath);
            }

            if (!allowNetwork)
            {
                return cacheExists ? LoadCached(cachePath) : null;
            }

            try
            {
                var data = Fetch(aid);
                var document = AniDbParser.ParseXml(data);
                var error = AniDbParser.GetError(document);

                if (error != null)
                {
                    if (error.Contains("not found", StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    if (error.Contains("banned", StringComparison.OrdinalIgnoreCase))
                    {
                        SetBannedUntil(DateTime.UtcNow + BanBackoff);
                    }

                    throw new AniDbException("AniDB returned an error for anime {0}: {1}", aid, error);
                }

                _diskProvider.EnsureFolder(Path.GetDirectoryName(cachePath));
                document.Save(cachePath);

                return document;
            }
            catch (Exception ex) when (cacheExists && ex is not SeriesNotFoundException)
            {
                _logger.Warn(ex, "Unable to refresh AniDB anime {0}, using cached data", aid);

                return LoadCached(cachePath);
            }
        }

        private byte[] Fetch(int aid)
        {
            if (!IsConfigured)
            {
                throw new AniDbException("AniDB is not configured. Register an HTTP client at anidb.net and enter its name and version in Settings > Metadata Source");
            }

            var bannedUntil = GetBannedUntil();

            if (DateTime.UtcNow < bannedUntil)
            {
                throw new AniDbException("AniDB has banned this server for sending too many requests. Try again in {0} (at {1:u})", FormatWait(bannedUntil - DateTime.UtcNow), bannedUntil);
            }

            lock (_requestLock)
            {
                while (_recentRequests.Count > 0 && DateTime.UtcNow - _recentRequests.Peek() > TimeSpan.FromHours(1))
                {
                    _recentRequests.Dequeue();
                }

                if (_recentRequests.Count >= MaxRequestsPerHour)
                {
                    var wait = _recentRequests.Peek().AddHours(1) - DateTime.UtcNow;

                    throw new AniDbException("AniDB limit reached ({0} requests an hour, to avoid an AniDB ban). Try again in {1}", MaxRequestsPerHour, FormatWait(wait));
                }

                _recentRequests.Enqueue(DateTime.UtcNow);
            }

            var builder = new HttpRequestBuilder(ApiUrl)
                .AddQueryParam("request", "anime")
                .AddQueryParam("client", _configService.AniDbClientName.Trim().ToLowerInvariant())
                .AddQueryParam("clientver", _configService.AniDbClientVersion)
                .AddQueryParam("protover", 1)
                .AddQueryParam("aid", aid)
                .WithRateLimit(RateLimitSeconds);

            if (_configService.AniDbUsername.IsNotNullOrWhiteSpace() && _configService.AniDbPassword.IsNotNullOrWhiteSpace())
            {
                builder.AddQueryParam("user", _configService.AniDbUsername.Trim());
                builder.AddQueryParam("pass", _configService.AniDbPassword);
            }

            var request = builder.Build();
            request.SuppressHttpError = true;

            _logger.Debug("Requesting anime {0} from AniDB", aid);

            var response = _httpClient.Get(request);

            if (response.HasHttpError)
            {
                throw new HttpException(request, response);
            }

            return response.ResponseData;
        }

        public static string FormatWait(TimeSpan wait)
        {
            var minutes = Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes));

            if (minutes < 60)
            {
                return minutes == 1 ? "1 minute" : $"{minutes} minutes";
            }

            var hours = minutes / 60;
            var rest = minutes % 60;
            var hourText = hours == 1 ? "1 hour" : $"{hours} hours";

            return rest == 0 ? hourText : $"{hourText} {rest} {(rest == 1 ? "minute" : "minutes")}";
        }

        // Kept on disk so restarts don't resume requests during a ban
        private string BanFilePath => Path.Combine(_appFolderInfo.GetAppDataPath(), "AniDB", "banned_until.txt");

        private DateTime GetBannedUntil()
        {
            if (_bannedUntil == null)
            {
                _bannedUntil = DateTime.MinValue;

                try
                {
                    if (_diskProvider.FileExists(BanFilePath) &&
                        DateTime.TryParse(_diskProvider.ReadAllText(BanFilePath).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var until))
                    {
                        _bannedUntil = until;
                    }
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Unable to read AniDB ban state");
                }
            }

            return _bannedUntil.Value;
        }

        private void SetBannedUntil(DateTime until)
        {
            _bannedUntil = until;
            _logger.Warn("AniDB has banned this IP address, AniDB requests are paused until {0:u}", until);

            try
            {
                _diskProvider.EnsureFolder(Path.GetDirectoryName(BanFilePath));
                _diskProvider.WriteAllText(BanFilePath, until.ToString("o", CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to save AniDB ban state");
            }
        }

        private static XDocument LoadCached(string path)
        {
            return XDocument.Load(path);
        }
    }
}

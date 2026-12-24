using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbTvdbMappingService
    {
        int? GetTvdbId(int aid);

        // AniDB anime for a TheTVDB series whose episodes line up with it (season 1 or absolute numbering),
        // later seasons are left out so their titles can't map episodes to the wrong season
        List<int> GetAniDbIds(int tvdbId);
    }

    public class AniDbTvdbMappings
    {
        public Dictionary<int, int> TvdbIdsByAid { get; } = new Dictionary<int, int>();
        public Dictionary<int, List<int>> AidsByTvdbId { get; } = new Dictionary<int, List<int>>();
    }

    // Maps AniDB anime to TheTVDB series using the community maintained Anime-Lists project,
    // so an AniDB result can be recognised as a series that is already in the library under its TVDB id.
    public class AniDbTvdbMappingService : IAniDbTvdbMappingService
    {
        public const string MappingUrl = "https://raw.githubusercontent.com/Anime-Lists/anime-lists/master/anime-list-master.xml";
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(6);

        private readonly IHttpClient _httpClient;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        private AniDbTvdbMappings _mappings;
        private DateTime _loadedFileTime;
        private DateTime _lastDownloadAttempt;

        public AniDbTvdbMappingService(IHttpClient httpClient, IDiskProvider diskProvider, IAppFolderInfo appFolderInfo, Logger logger)
        {
            _httpClient = httpClient;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _logger = logger;
        }

        private string CachePath => Path.Combine(_appFolderInfo.GetAppDataPath(), "AniDB", "anime-list-master.xml");

        public int? GetTvdbId(int aid)
        {
            try
            {
                var mappings = EnsureLoaded();

                return mappings != null && mappings.TvdbIdsByAid.TryGetValue(aid, out var tvdbId) ? tvdbId : null;
            }
            catch (Exception ex)
            {
                // A missing mapping only means duplicates aren't detected, never fail the caller
                _logger.Debug(ex, "Unable to look up the TVDB id for AniDB anime {0}", aid);

                return null;
            }
        }

        public List<int> GetAniDbIds(int tvdbId)
        {
            try
            {
                var mappings = EnsureLoaded();

                return mappings != null && mappings.AidsByTvdbId.TryGetValue(tvdbId, out var aids) ? aids : new List<int>();
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "Unable to look up AniDB ids for TVDB series {0}", tvdbId);

                return new List<int>();
            }
        }

        public static AniDbTvdbMappings ParseMappings(Stream stream)
        {
            var result = new AniDbTvdbMappings();
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreComments = true, IgnoreWhitespace = true };

            using var reader = XmlReader.Create(stream, settings);

            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Name != "anime")
                {
                    continue;
                }

                // tvdbid can also be "movie", "hentai", "OVA", "unknown" etc for anime that aren't on TheTVDB
                if (int.TryParse(reader.GetAttribute("anidbid"), NumberStyles.None, CultureInfo.InvariantCulture, out var aid) &&
                    int.TryParse(reader.GetAttribute("tvdbid"), NumberStyles.None, CultureInfo.InvariantCulture, out var tvdbId) &&
                    aid > 0 && tvdbId > 0)
                {
                    result.TvdbIdsByAid[aid] = tvdbId;

                    var defaultSeason = reader.GetAttribute("defaulttvdbseason") ?? reader.GetAttribute("defaulttvseason");

                    if (defaultSeason == "1" || defaultSeason == "a")
                    {
                        if (!result.AidsByTvdbId.TryGetValue(tvdbId, out var aids))
                        {
                            aids = new List<int>();
                            result.AidsByTvdbId[tvdbId] = aids;
                        }

                        aids.Add(aid);
                    }
                }
            }

            return result;
        }

        private AniDbTvdbMappings EnsureLoaded()
        {
            lock (_lock)
            {
                var path = CachePath;
                var fileExists = _diskProvider.FileExists(path);
                var fileTime = fileExists ? _diskProvider.FileGetLastWrite(path) : DateTime.MinValue;

                if ((!fileExists || DateTime.UtcNow - fileTime > MaxAge) && DateTime.UtcNow - _lastDownloadAttempt > RetryAfterFailure)
                {
                    _lastDownloadAttempt = DateTime.UtcNow;

                    try
                    {
                        Download(path);
                        fileExists = true;
                        fileTime = _diskProvider.FileGetLastWrite(path);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Unable to download the AniDB to TVDB mapping list");
                    }
                }

                if (!fileExists)
                {
                    return null;
                }

                if (_mappings == null || _loadedFileTime != fileTime)
                {
                    using var stream = File.OpenRead(path);
                    _mappings = ParseMappings(stream);
                    _loadedFileTime = fileTime;

                    _logger.Debug("Loaded {0} AniDB to TVDB mappings", _mappings.TvdbIdsByAid.Count);
                }

                return _mappings;
            }
        }

        private void Download(string path)
        {
            _logger.Info("Downloading AniDB to TVDB mapping list");

            var request = new HttpRequest(MappingUrl);
            request.AllowAutoRedirect = true;

            var data = _httpClient.Get(request).ResponseData;

            // Make sure what we got parses before replacing the cached copy
            using (var stream = new MemoryStream(data))
            {
                if (ParseMappings(stream).TvdbIdsByAid.Count == 0)
                {
                    throw new AniDbException("AniDB to TVDB mapping list was empty");
                }
            }

            _diskProvider.EnsureFolder(Path.GetDirectoryName(path));

            var tempPath = path + ".tmp";
            File.WriteAllBytes(tempPath, data);
            _diskProvider.MoveFile(tempPath, path, true);
        }
    }
}

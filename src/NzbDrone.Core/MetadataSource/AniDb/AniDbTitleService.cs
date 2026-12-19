using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbTitleService
    {
        List<IGrouping<int, AniDbTitle>> Search(string term, int limit);
        List<AniDbTitle> GetTitles(int aid);
    }

    public class AniDbTitleService : IAniDbTitleService
    {
        // AniDB asks clients not to download the title dump more than once per day
        public const string TitleDumpUrl = "https://anidb.net/api/anime-titles.xml.gz";
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

        private readonly IHttpClient _httpClient;
        private readonly IDiskProvider _diskProvider;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly Logger _logger;
        private readonly object _lock = new object();

        private Dictionary<int, List<AniDbTitle>> _titlesByAid;
        private List<IndexedTitle> _index;
        private DateTime _loadedFileTime;
        private DateTime _lastDownloadAttempt;

        public AniDbTitleService(IHttpClient httpClient, IDiskProvider diskProvider, IAppFolderInfo appFolderInfo, Logger logger)
        {
            _httpClient = httpClient;
            _diskProvider = diskProvider;
            _appFolderInfo = appFolderInfo;
            _logger = logger;
        }

        private string CachePath => Path.Combine(_appFolderInfo.GetAppDataPath(), "AniDB", "anime-titles.xml.gz");

        public List<IGrouping<int, AniDbTitle>> Search(string term, int limit)
        {
            EnsureLoaded();

            var cleanTerm = term.CleanSeriesTitle();
            var lowerTerm = term.Trim().ToLowerInvariant();

            if (cleanTerm.IsNullOrWhiteSpace() && lowerTerm.IsNullOrWhiteSpace())
            {
                return new List<IGrouping<int, AniDbTitle>>();
            }

            var words = lowerTerm.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var scores = new Dictionary<int, int>();

            foreach (var entry in _index)
            {
                var score = Score(entry, cleanTerm, lowerTerm, words);

                if (score <= 0)
                {
                    continue;
                }

                if (entry.Title.Type == "main" || entry.Title.Type == "official")
                {
                    score += 5;
                }

                if (!scores.TryGetValue(entry.Title.Aid, out var existing) || existing < score)
                {
                    scores[entry.Title.Aid] = score;
                }
            }

            return scores
                .OrderByDescending(s => s.Value)
                .ThenBy(s => s.Key)
                .Take(limit)
                .SelectMany(s => _titlesByAid[s.Key])
                .GroupBy(t => t.Aid)
                .ToList();
        }

        public List<AniDbTitle> GetTitles(int aid)
        {
            EnsureLoaded();

            return _titlesByAid.TryGetValue(aid, out var titles) ? titles : new List<AniDbTitle>();
        }

        private static int Score(IndexedTitle entry, string cleanTerm, string lowerTerm, string[] words)
        {
            if (cleanTerm.IsNotNullOrWhiteSpace() && entry.CleanTitle.IsNotNullOrWhiteSpace())
            {
                if (entry.CleanTitle == cleanTerm)
                {
                    return 100;
                }

                if (entry.CleanTitle.StartsWith(cleanTerm, StringComparison.Ordinal))
                {
                    return 80;
                }

                if (cleanTerm.Length >= 3 && entry.CleanTitle.Contains(cleanTerm, StringComparison.Ordinal))
                {
                    return 60;
                }
            }

            // Non-latin titles can clean down to nothing, fall back to a plain comparison
            if (entry.LowerTitle == lowerTerm)
            {
                return 100;
            }

            if (lowerTerm.Length >= 2 && entry.LowerTitle.Contains(lowerTerm, StringComparison.Ordinal))
            {
                return 50;
            }

            if (words.Length > 1 && words.All(w => entry.LowerTitle.Contains(w, StringComparison.Ordinal)))
            {
                return 40;
            }

            return 0;
        }

        private void EnsureLoaded()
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
                        if (!fileExists)
                        {
                            throw new AniDbException("Unable to download the AniDB title list: {0}", ex, ex.Message);
                        }

                        _logger.Warn(ex, "Unable to refresh the AniDB title list, using the cached copy");
                    }
                }

                if (!fileExists)
                {
                    throw new AniDbException("The AniDB title list is not available yet, try again later");
                }

                if (_index != null && _loadedFileTime == fileTime)
                {
                    return;
                }

                var titles = AniDbParser.ParseTitleDump(AniDbParser.ParseXml(File.ReadAllBytes(path)));

                _titlesByAid = titles.GroupBy(t => t.Aid).ToDictionary(g => g.Key, g => g.ToList());
                _index = titles.Select(t => new IndexedTitle(t)).ToList();
                _loadedFileTime = fileTime;

                _logger.Debug("Loaded {0} AniDB titles for {1} anime", titles.Count, _titlesByAid.Count);
            }
        }

        private void Download(string path)
        {
            _logger.Info("Downloading AniDB title list");

            var request = new HttpRequest(TitleDumpUrl);
            request.AllowAutoRedirect = true;

            var response = _httpClient.Get(request);
            var data = response.ResponseData;

            // Make sure what we got parses before replacing the cached copy
            var titles = AniDbParser.ParseTitleDump(AniDbParser.ParseXml(data));

            if (titles.Count == 0)
            {
                throw new AniDbException("AniDB title list was empty");
            }

            _diskProvider.EnsureFolder(Path.GetDirectoryName(path));

            var tempPath = path + ".tmp";
            File.WriteAllBytes(tempPath, data);
            _diskProvider.MoveFile(tempPath, path, true);
        }

        private class IndexedTitle
        {
            public IndexedTitle(AniDbTitle title)
            {
                Title = title;
                CleanTitle = title.Title.CleanSeriesTitle();
                LowerTitle = title.Title.ToLowerInvariant();
            }

            public AniDbTitle Title { get; }
            public string CleanTitle { get; }
            public string LowerTitle { get; }
        }
    }
}

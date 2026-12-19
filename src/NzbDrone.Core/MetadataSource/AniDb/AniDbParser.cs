using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public static class AniDbParser
    {
        public const string ImageBaseUrl = "https://cdn-eu.anidb.net/images/main/";

        private const int EpisodeTypeRegular = 1;
        private const int EpisodeTypeSpecial = 2;

        private static readonly XNamespace XmlNs = XNamespace.Xml;

        // AniDB descriptions contain links such as "http://anidb.net/cr1234 [Some Name]", keep only the name.
        private static readonly Regex DescriptionLinkRegex = new Regex(@"https?://anidb\.net/\S+\s*\[([^\]]+)\]", RegexOptions.Compiled);

        public static byte[] Decompress(byte[] data)
        {
            if (data == null || data.Length < 2 || data[0] != 0x1f || data[1] != 0x8b)
            {
                return data;
            }

            using var input = new MemoryStream(data);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);

            return output.ToArray();
        }

        public static XDocument ParseXml(byte[] data)
        {
            var bytes = Decompress(data);

            using var stream = new MemoryStream(bytes);

            return XDocument.Load(stream);
        }

        public static string GetError(XDocument document)
        {
            var root = document.Root;

            if (root != null && root.Name.LocalName == "error")
            {
                var code = (string)root.Attribute("code");
                var message = root.Value.Trim();

                return code.IsNotNullOrWhiteSpace() ? $"{message} (code {code})" : message;
            }

            return null;
        }

        public static List<AniDbTitle> ParseTitleDump(XDocument document)
        {
            var result = new List<AniDbTitle>();

            foreach (var anime in document.Root?.Elements("anime") ?? Enumerable.Empty<XElement>())
            {
                if (!int.TryParse((string)anime.Attribute("aid"), out var aid))
                {
                    continue;
                }

                foreach (var title in anime.Elements("title"))
                {
                    var text = title.Value.Trim();

                    if (text.IsNullOrWhiteSpace())
                    {
                        continue;
                    }

                    result.Add(new AniDbTitle
                    {
                        Aid = aid,
                        Title = text,
                        Type = (string)title.Attribute("type") ?? "main",
                        Language = (string)title.Attribute(XmlNs + "lang") ?? string.Empty
                    });
                }
            }

            return result;
        }

        public static Tuple<Series, List<Episode>> ParseAnime(XDocument document, Language language, DateTime now)
        {
            var error = GetError(document);

            if (error != null)
            {
                throw new AniDbException("AniDB returned an error: {0}", error);
            }

            var anime = document.Root;

            if (anime == null || anime.Name.LocalName != "anime" || !int.TryParse((string)anime.Attribute("id"), out var aid))
            {
                throw new AniDbException("Unexpected response from AniDB");
            }

            var preferredLanguage = GetTwoLetterCode(language);
            var titles = anime.Element("titles")?.Elements("title").ToList() ?? new List<XElement>();
            var mainTitle = titles.FirstOrDefault(t => (string)t.Attribute("type") == "main")?.Value.Trim();
            var title = PickTitle(titles, preferredLanguage) ?? mainTitle ?? $"AniDB {aid}";
            var japaneseTitle = titles.FirstOrDefault(t => (string)t.Attribute("type") == "official" && (string)t.Attribute(XmlNs + "lang") == "ja")?.Value.Trim();

            var series = new Series
            {
                TvdbId = AniDbIds.ToSeriesId(aid),
                Title = title,
                CleanTitle = title.CleanSeriesTitle(),
                SortTitle = SeriesTitleNormalizer.Normalize(title, AniDbIds.ToSeriesId(aid)),
                SeriesType = SeriesTypes.Anime,
                Monitored = true,
                Overview = CleanDescription((string)anime.Element("description")),
                TitleSlug = BuildSlug(mainTitle ?? title, aid),
                Network = anime.Element("creators")?.Elements("name").FirstOrDefault(c => (string)c.Attribute("type") == "Animation Work")?.Value.Trim(),
                OriginalCountry = "jp"
            };

            if (japaneseTitle.IsNotNullOrWhiteSpace())
            {
                series.OriginalLanguage = Language.Japanese;
                series.OriginalTitle = mainTitle ?? japaneseTitle;
                series.CleanOriginalTitle = series.OriginalTitle.CleanSeriesTitle();
            }

            if ((string)anime.Attribute("restricted") == "true")
            {
                series.Certification = "18+";
            }

            var startDate = ParseDate((string)anime.Element("startdate"));
            var endDate = ParseDate((string)anime.Element("enddate"));

            if (startDate.HasValue)
            {
                series.FirstAired = startDate;
                series.Year = startDate.Value.Year;
            }

            if (endDate.HasValue)
            {
                series.LastAired = endDate;
            }

            var permanentRating = anime.Element("ratings")?.Element("permanent");

            if (permanentRating != null && decimal.TryParse(permanentRating.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ratingValue))
            {
                int.TryParse((string)permanentRating.Attribute("count"), out var votes);
                series.Ratings = new Ratings { Value = ratingValue, Votes = votes };
            }
            else
            {
                series.Ratings = new Ratings();
            }

            series.Genres = (anime.Element("tags")?.Elements("tag") ?? Enumerable.Empty<XElement>())
                .Select(t => new { Name = t.Element("name")?.Value.Trim(), Weight = ParseInt((string)t.Attribute("weight")) ?? 0 })
                .Where(t => t.Name.IsNotNullOrWhiteSpace() && t.Weight >= 300)
                .OrderByDescending(t => t.Weight)
                .Select(t => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.Name))
                .Distinct()
                .Take(5)
                .ToList();

            var picture = (string)anime.Element("picture");

            if (picture.IsNotNullOrWhiteSpace())
            {
                series.Images.Add(new MediaCover.MediaCover
                {
                    CoverType = MediaCoverTypes.Poster,
                    RemoteUrl = ImageBaseUrl + picture.Trim()
                });
            }

            var episodes = ParseEpisodes(anime, preferredLanguage);

            var runtimes = episodes.Where(e => e.SeasonNumber > 0 && e.Runtime > 0).Select(e => e.Runtime).OrderBy(r => r).ToList();

            if (runtimes.Any())
            {
                series.Runtime = runtimes[runtimes.Count / 2];
            }

            series.Status = GetStatus(anime, startDate, endDate, episodes, now);

            series.Seasons = episodes.Select(e => e.SeasonNumber)
                .Distinct()
                .OrderBy(s => s)
                .Select(s => new Season { SeasonNumber = s, Monitored = s > 0, Images = new List<MediaCover.MediaCover>() })
                .ToList();

            if (!series.Seasons.Any(s => s.SeasonNumber == 1))
            {
                series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true, Images = new List<MediaCover.MediaCover>() });
                series.Seasons = series.Seasons.OrderBy(s => s.SeasonNumber).ToList();
            }

            series.SeasonTypes = new List<SeasonType>
            {
                new SeasonType
                {
                    Name = "AniDB",
                    Type = SeasonType.Official,
                    SeasonNumbers = series.Seasons.Select(s => s.SeasonNumber).ToList(),
                    EpisodeCount = episodes.Count
                }
            };

            series.Translations = titles
                .Where(t => (string)t.Attribute("type") == "official")
                .Select(t => new { Language = IsoLanguages.Find((string)t.Attribute(XmlNs + "lang") ?? string.Empty)?.Language, Title = t.Value.Trim() })
                .Where(t => t.Language != null && t.Title.IsNotNullOrWhiteSpace())
                .DistinctBy(t => t.Language)
                .Select(t => new SeriesTranslation { Language = t.Language, Title = t.Title, CleanTitle = t.Title.CleanSeriesTitle() })
                .ToList();

            return new Tuple<Series, List<Episode>>(series, episodes);
        }

        public static Series MapSearchResult(int aid, IEnumerable<AniDbTitle> titles, Language language)
        {
            var titleList = titles.ToList();
            var preferredLanguage = GetTwoLetterCode(language);
            var mainTitle = titleList.FirstOrDefault(t => t.Type == "main")?.Title;
            var title = titleList.FirstOrDefault(t => t.Type == "official" && t.Language == preferredLanguage)?.Title ?? mainTitle ?? titleList.First().Title;

            var series = new Series
            {
                TvdbId = AniDbIds.ToSeriesId(aid),
                Title = title,
                CleanTitle = title.CleanSeriesTitle(),
                SortTitle = SeriesTitleNormalizer.Normalize(title, AniDbIds.ToSeriesId(aid)),
                TitleSlug = BuildSlug(mainTitle ?? title, aid),
                SeriesType = SeriesTypes.Anime,
                Status = SeriesStatusType.Continuing,
                Monitored = true,
                Ratings = new Ratings(),
                Overview = "From AniDB. Full details are loaded when the series is added."
            };

            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true, Images = new List<MediaCover.MediaCover>() });

            return series;
        }

        public static string BuildSlug(string title, int aid)
        {
            var slug = title.ToUrlSlug();

            return slug.IsNullOrWhiteSpace() ? $"anidb-{aid}" : $"{slug}-anidb-{aid}";
        }

        private static List<Episode> ParseEpisodes(XElement anime, string preferredLanguage)
        {
            var episodes = new List<Episode>();

            foreach (var element in anime.Element("episodes")?.Elements("episode") ?? Enumerable.Empty<XElement>())
            {
                var epno = element.Element("epno");

                if (epno == null || !int.TryParse((string)element.Attribute("id"), out var eid))
                {
                    continue;
                }

                var type = ParseInt((string)epno.Attribute("type")) ?? EpisodeTypeRegular;

                if (type != EpisodeTypeRegular && type != EpisodeTypeSpecial)
                {
                    // Credits, trailers, parodies and "other" entries are not real episodes
                    continue;
                }

                var number = ParseInt(new string(epno.Value.Where(char.IsDigit).ToArray()));

                if (!number.HasValue || number.Value <= 0)
                {
                    continue;
                }

                var episode = new Episode
                {
                    TvdbId = AniDbIds.ToEpisodeId(eid),
                    SeasonNumber = type == EpisodeTypeRegular ? 1 : 0,
                    EpisodeNumber = number.Value,
                    AbsoluteEpisodeNumber = type == EpisodeTypeRegular ? number.Value : null,
                    Title = PickTitle(element.Elements("title").ToList(), preferredLanguage),
                    Overview = CleanDescription((string)element.Element("summary")),
                    Runtime = ParseInt((string)element.Element("length")) ?? 0,
                    Ratings = new Ratings()
                };

                var rating = element.Element("rating");

                if (rating != null && decimal.TryParse(rating.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ratingValue))
                {
                    episode.Ratings = new Ratings { Value = ratingValue, Votes = ParseInt((string)rating.Attribute("votes")) ?? 0 };
                }

                var airDate = ParseDate((string)element.Element("airdate"));

                if (airDate.HasValue)
                {
                    episode.AirDate = airDate.Value.ToString(Episode.AIR_DATE_FORMAT, CultureInfo.InvariantCulture);
                    episode.AirDateUtc = airDate.Value;
                }

                episodes.Add(episode);
            }

            return episodes
                .DistinctBy(e => new { e.SeasonNumber, e.EpisodeNumber })
                .OrderBy(e => e.SeasonNumber == 0 ? 1 : 0)
                .ThenBy(e => e.SeasonNumber)
                .ThenBy(e => e.EpisodeNumber)
                .ToList();
        }

        private static SeriesStatusType GetStatus(XElement anime, DateTime? startDate, DateTime? endDate, List<Episode> episodes, DateTime now)
        {
            if (!startDate.HasValue || startDate.Value > now)
            {
                return SeriesStatusType.Upcoming;
            }

            if (endDate.HasValue && endDate.Value <= now)
            {
                return SeriesStatusType.Ended;
            }

            var episodeCount = ParseInt((string)anime.Element("episodecount")) ?? 0;
            var airedRegular = episodes.Count(e => e.SeasonNumber > 0 && e.AirDateUtc.HasValue && e.AirDateUtc.Value <= now);

            // Single OVAs / movies often have no end date
            if (episodeCount > 0 && airedRegular >= episodeCount)
            {
                return SeriesStatusType.Ended;
            }

            return SeriesStatusType.Continuing;
        }

        private static string PickTitle(List<XElement> titles, string preferredLanguage)
        {
            string Find(string lang, params string[] types)
            {
                return titles.FirstOrDefault(t =>
                    (string)t.Attribute(XmlNs + "lang") == lang &&
                    (types.Length == 0 || types.Contains((string)t.Attribute("type") ?? string.Empty)))?.Value.Trim();
            }

            // Series titles have a type attribute, episode titles do not
            var hasTypes = titles.Any(t => t.Attribute("type") != null);

            if (hasTypes)
            {
                return Find(preferredLanguage, "official") ??
                       titles.FirstOrDefault(t => (string)t.Attribute("type") == "main")?.Value.Trim();
            }

            return Find(preferredLanguage) ?? Find("en") ?? Find("x-jat") ?? titles.FirstOrDefault()?.Value.Trim();
        }

        private static string GetTwoLetterCode(Language language)
        {
            return IsoLanguages.Get(language ?? Language.English)?.TwoLetterCode ?? "en";
        }

        private static string CleanDescription(string description)
        {
            if (description.IsNullOrWhiteSpace())
            {
                return null;
            }

            var result = DescriptionLinkRegex.Replace(description, "$1");

            return result.Trim();
        }

        private static DateTime? ParseDate(string value)
        {
            if (value.IsNullOrWhiteSpace())
            {
                return null;
            }

            // AniDB dates can be "yyyy-MM-dd", "yyyy-MM" or "yyyy"
            var formats = new[] { "yyyy-MM-dd", "yyyy-MM", "yyyy" };

            if (DateTime.TryParseExact(value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
            {
                return date;
            }

            return null;
        }

        private static int? ParseInt(string value)
        {
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null;
        }
    }
}

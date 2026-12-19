using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbParserFixture
    {
        public const string AnimeXml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<anime id=""1234"" restricted=""true"">
  <type>OVA</type>
  <episodecount>2</episodecount>
  <startdate>2005-03-01</startdate>
  <enddate>2005-06-01</enddate>
  <titles>
    <title xml:lang=""x-jat"" type=""main"">Kagami no Mori</title>
    <title xml:lang=""en"" type=""official"">Forest of Mirrors</title>
    <title xml:lang=""ja"" type=""official"">鏡の森</title>
    <title xml:lang=""en"" type=""synonym"">Mirror Forest</title>
  </titles>
  <description>Based on a novel by http://anidb.net/cr42 [Some Author]. A story.</description>
  <ratings>
    <permanent count=""321"">6.45</permanent>
    <temporary count=""330"">6.50</temporary>
  </ratings>
  <picture>98765.jpg</picture>
  <creators>
    <name id=""1"" type=""Direction"">Somebody</name>
    <name id=""2"" type=""Animation Work"">Studio Example</name>
  </creators>
  <tags>
    <tag id=""1"" weight=""600""><name>fantasy</name></tag>
    <tag id=""2"" weight=""0""><name>maintenance tags</name></tag>
    <tag id=""3"" weight=""400""><name>romance</name></tag>
  </tags>
  <episodes>
    <episode id=""500""><epno type=""1"">1</epno><length>30</length><airdate>2005-03-01</airdate><rating votes=""10"">5.50</rating><title xml:lang=""ja"">第一話</title><title xml:lang=""en"">First Night</title><summary>Episode one.</summary></episode>
    <episode id=""501""><epno type=""1"">2</epno><length>30</length><airdate>2005-06-01</airdate><title xml:lang=""x-jat"">Futatsume</title></episode>
    <episode id=""502""><epno type=""2"">S1</epno><length>5</length><title xml:lang=""en"">Omake</title></episode>
    <episode id=""503""><epno type=""3"">C1</epno><length>1</length><title xml:lang=""en"">Opening</title></episode>
    <episode id=""504""><epno type=""4"">T1</epno><length>1</length><title xml:lang=""en"">Trailer</title></episode>
  </episodes>
</anime>";

        private static readonly DateTime Now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static XDocument Doc(string xml) => XDocument.Parse(xml);

        [Test]
        public void should_map_series()
        {
            var series = AniDbParser.ParseAnime(Doc(AnimeXml), Language.English, Now).Item1;

            series.TvdbId.Should().Be(-1234);
            series.Title.Should().Be("Forest of Mirrors");
            series.OriginalTitle.Should().Be("Kagami no Mori");
            series.OriginalLanguage.Should().Be(Language.Japanese);
            series.SeriesType.Should().Be(SeriesTypes.Anime);
            series.Status.Should().Be(SeriesStatusType.Ended);
            series.Year.Should().Be(2005);
            series.Certification.Should().Be("18+");
            series.Network.Should().Be("Studio Example");
            series.Runtime.Should().Be(30);
            series.Overview.Should().Be("Based on a novel by Some Author. A story.");
            series.Ratings.Value.Should().Be(6.45m);
            series.Ratings.Votes.Should().Be(321);
            series.Genres.Should().Equal("Fantasy", "Romance");
            series.TitleSlug.Should().Be("kagami-no-mori-anidb-1234");
            series.Images.Should().ContainSingle(i => i.CoverType == MediaCoverTypes.Poster && i.RemoteUrl == AniDbParser.ImageBaseUrl + "98765.jpg");
            series.Seasons.Select(s => s.SeasonNumber).Should().Equal(0, 1);
            series.Seasons.Single(s => s.SeasonNumber == 0).Monitored.Should().BeFalse();
            series.SeasonTypes.Should().ContainSingle(s => s.Type == SeasonType.Official);
        }

        [Test]
        public void should_use_main_title_when_no_official_title_in_language()
        {
            var series = AniDbParser.ParseAnime(Doc(AnimeXml), Language.French, Now).Item1;

            series.Title.Should().Be("Kagami no Mori");
        }

        [Test]
        public void should_map_regular_episodes_and_specials_only()
        {
            var episodes = AniDbParser.ParseAnime(Doc(AnimeXml), Language.English, Now).Item2;

            episodes.Should().HaveCount(3);

            var first = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 1);
            first.TvdbId.Should().Be(-500);
            first.AbsoluteEpisodeNumber.Should().Be(1);
            first.Title.Should().Be("First Night");
            first.AirDate.Should().Be("2005-03-01");
            first.AirDateUtc.Should().Be(new DateTime(2005, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            first.Ratings.Value.Should().Be(5.5m);

            episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 2).Title.Should().Be("Futatsume");

            var special = episodes.Single(e => e.SeasonNumber == 0);
            special.EpisodeNumber.Should().Be(1);
            special.AbsoluteEpisodeNumber.Should().BeNull();
            special.Title.Should().Be("Omake");
        }

        [Test]
        public void should_be_continuing_when_not_all_episodes_have_aired()
        {
            var xml = AnimeXml.Replace("<enddate>2005-06-01</enddate>", string.Empty)
                              .Replace("<episodecount>2</episodecount>", "<episodecount>12</episodecount>");

            AniDbParser.ParseAnime(Doc(xml), Language.English, Now).Item1.Status.Should().Be(SeriesStatusType.Continuing);
        }

        [Test]
        public void should_be_ended_when_all_episodes_aired_without_end_date()
        {
            var xml = AnimeXml.Replace("<enddate>2005-06-01</enddate>", string.Empty);

            AniDbParser.ParseAnime(Doc(xml), Language.English, Now).Item1.Status.Should().Be(SeriesStatusType.Ended);
        }

        [Test]
        public void should_be_upcoming_when_start_date_in_future()
        {
            var xml = AnimeXml.Replace("<startdate>2005-03-01</startdate>", "<startdate>2027-04</startdate>")
                              .Replace("<enddate>2005-06-01</enddate>", string.Empty);

            AniDbParser.ParseAnime(Doc(xml), Language.English, Now).Item1.Status.Should().Be(SeriesStatusType.Upcoming);
        }

        [Test]
        public void should_throw_on_error_response()
        {
            Assert.Throws<AniDbException>(() => AniDbParser.ParseAnime(Doc(@"<error code=""302"">client version missing or invalid</error>"), Language.English, Now));
        }

        [Test]
        public void should_parse_gzipped_title_dump()
        {
            var xml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<animetitles>
  <anime aid=""1"">
    <title xml:lang=""x-jat"" type=""main"">Seikai no Monshou</title>
    <title xml:lang=""en"" type=""official"">Crest of the Stars</title>
  </anime>
  <anime aid=""2""><title xml:lang=""x-jat"" type=""main"">Another</title></anime>
</animetitles>";

            using var output = new MemoryStream();

            using (var gzip = new GZipStream(output, CompressionMode.Compress, true))
            {
                var bytes = Encoding.UTF8.GetBytes(xml);
                gzip.Write(bytes, 0, bytes.Length);
            }

            var titles = AniDbParser.ParseTitleDump(AniDbParser.ParseXml(output.ToArray()));

            titles.Should().HaveCount(3);
            titles.Should().Contain(t => t.Aid == 1 && t.Title == "Crest of the Stars" && t.Type == "official" && t.Language == "en");
            titles.Should().Contain(t => t.Aid == 2 && t.Type == "main");
        }

        [Test]
        public void should_map_search_result_from_titles()
        {
            var titles = new[]
            {
                new AniDbTitle { Aid = 7, Title = "Kagami no Mori", Type = "main", Language = "x-jat" },
                new AniDbTitle { Aid = 7, Title = "Forest of Mirrors", Type = "official", Language = "en" }
            };

            var series = AniDbParser.MapSearchResult(7, titles, Language.English);

            series.TvdbId.Should().Be(-7);
            series.Title.Should().Be("Forest of Mirrors");
            series.SeriesType.Should().Be(SeriesTypes.Anime);
            series.TitleSlug.Should().Be("kagami-no-mori-anidb-7");
        }
    }
}

using System.IO;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbTvdbMappingServiceFixture : CoreTest
    {
        private const string Mappings = @"<?xml version=""1.0"" encoding=""utf-8""?>
<anime-list>
  <anime anidbid=""1"" tvdbid=""72025"" defaulttvdbseason=""1"" episodeoffset="""" tmdbid="""" imdbid="""">
    <name>Seikai no Monshou</name>
    <mapping-list>
      <mapping anidbseason=""0"" tvdbseason=""0"">;1-5;</mapping>
    </mapping-list>
  </anime>
  <anime anidbid=""2"" tvdbid=""movie"" defaulttvdbseason=""1"">
    <name>Some Movie</name>
  </anime>
  <anime anidbid=""3"" tvdbid=""hentai"">
    <name>Something</name>
  </anime>
  <anime anidbid=""4"" tvdbid=""72025"" defaulttvdbseason=""2"">
    <name>Seikai no Senki</name>
  </anime>
</anime-list>";

        [Test]
        public void should_parse_numeric_tvdb_ids_only()
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Mappings));

            var result = AniDbTvdbMappingService.ParseMappings(stream);

            result.TvdbIdsByAid.Should().HaveCount(2);
            result.TvdbIdsByAid[1].Should().Be(72025);
            result.TvdbIdsByAid[4].Should().Be(72025);
            result.TvdbIdsByAid.Should().NotContainKey(2);
            result.TvdbIdsByAid.Should().NotContainKey(3);
        }

        [Test]
        public void should_only_map_tvdb_series_to_first_season_or_absolute_anime()
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Mappings));

            var result = AniDbTvdbMappingService.ParseMappings(stream);

            result.AidsByTvdbId[72025].Should().Equal(1);
        }
    }
}

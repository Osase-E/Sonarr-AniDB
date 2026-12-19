using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbSceneMappingProviderFixture
    {
        [Test]
        public void should_map_romaji_and_english_titles_except_series_title()
        {
            var series = new Series { TvdbId = -17071, Title = "Love Me: Kaede and Suzu The Animation" };
            series.CleanTitle = series.Title.CleanSeriesTitle();

            var titles = new[]
            {
                new AniDbTitle { Aid = 17071, Title = "Love Me: Kaede to Suzu The Animation", Type = "main", Language = "x-jat" },
                new AniDbTitle { Aid = 17071, Title = "Love Me: Kaede and Suzu The Animation", Type = "official", Language = "en" },
                new AniDbTitle { Aid = 17071, Title = "らぶみー『楓と鈴』 THE ANIMATION", Type = "official", Language = "ja" },
                new AniDbTitle { Aid = 17071, Title = "Kaede to Suzu", Type = "synonym", Language = "x-jat" },
                new AniDbTitle { Aid = 17071, Title = "LM", Type = "short", Language = "x-jat" }
            };

            var mappings = AniDbSceneMappingProvider.GetMappings(series, titles);

            mappings.Select(m => m.SearchTerm).Should().Equal("Love Me: Kaede to Suzu The Animation", "Kaede to Suzu");
            mappings.Should().OnlyContain(m => m.TvdbId == -17071 && m.SeasonNumber == -1 && m.SceneSeasonNumber == -1 && m.SceneOrigin == null);
            mappings.Select(m => m.MappingId).Should().OnlyHaveUniqueItems();
        }
    }
}

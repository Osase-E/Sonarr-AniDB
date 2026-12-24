using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DataAugmentation.Scene;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AnimeTitleMatcherFixture : CoreTest<AnimeTitleMatcher>
    {
        private const string ReleaseTitle = "Mouse Cursor de Genjitsu wo Sousa Dekiru You ni Natta node, Onna no Ko wo Ippai Click Shimaasu";

        [TestCase("Mouse Cursor de Genjitsu o Sousa Dekiru You ni Natta no de, Onnanoko o Ippai Click Shima~su")]
        [TestCase("Mouse Cursor de Genjitsu wo Sousa Dekiru You ni Natta node, Onnanoko wo Ippai Click Shimasu")]
        public void should_match_romaji_spelling_variants(string aniDbTitle)
        {
            AnimeTitleMatcher.Matches(ReleaseTitle, aniDbTitle).Should().BeTrue();
        }

        [TestCase("Ore no Imouto ga Konna ni Kawaii Wake ga Nai", "Ore no Imouto ga Konna ni Kawaii Wake ga Nai.", true)]
        [TestCase("Shingeki no Kyojin", "Shingeki no Kyoujin", true)]
        [TestCase("Shingeki no Kyojin", "Shingeki no Kyojin 2", false)]
        [TestCase("Bocchi", "Bocchi", false)]
        public void should_only_match_equivalent_titles(string release, string series, bool expected)
        {
            AnimeTitleMatcher.Matches(release, series).Should().Be(expected);
        }

        private void GivenSeries(params Series[] series)
        {
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series>(series));

            foreach (var s in series)
            {
                Mocker.GetMock<ISeriesService>().Setup(x => x.GetSeries(s.Id)).Returns(s);
            }
        }

        [Test]
        public void should_find_anime_series_by_scene_mapping_title()
        {
            var series = new Series { Id = 1, TvdbId = 473125, SeriesType = SeriesTypes.Anime, Title = "Now That I Can Control Reality With A Mouse Cursor" };
            GivenSeries(series);
            Mocker.GetMock<ISceneMappingService>()
                  .Setup(s => s.FindByTvdbId(473125))
                  .Returns(new List<SceneMapping> { new SceneMapping { TvdbId = 473125, Title = "Mouse Cursor de Genjitsu o Sousa Dekiru You ni Natta no de, Onnanoko o Ippai Click Shima~su" } });

            Subject.FindSeries(ReleaseTitle).Should().Be(series);
        }

        [Test]
        public void should_not_match_standard_series()
        {
            GivenSeries(new Series { Id = 1, TvdbId = 5, SeriesType = SeriesTypes.Standard, Title = "Shingeki no Kyoujin" });

            Subject.FindSeries("Shingeki no Kyojin").Should().BeNull();
        }

        [Test]
        public void should_not_match_when_title_is_ambiguous()
        {
            GivenSeries(new Series { Id = 1, TvdbId = 5, SeriesType = SeriesTypes.Anime, Title = "Shingeki no Kyoujin" },
                        new Series { Id = 2, TvdbId = 6, SeriesType = SeriesTypes.Anime, Title = "Shingeki no Kyojin" });

            Subject.FindSeries("Shingeki no Kyojin").Should().BeNull();
        }
    }
}

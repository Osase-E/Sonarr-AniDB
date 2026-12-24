using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class MetadataSourceRouterFixture : CoreTest<MetadataSourceRouter>
    {
        private Series _tvdbSeries;
        private Series _aniDbSeries;

        [SetUp]
        public void Setup()
        {
            _tvdbSeries = new Series { TvdbId = 100, Title = "From TVDB" };
            _aniDbSeries = new Series { TvdbId = -200, Title = "From AniDB" };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbEnabled).Returns(true);

            Mocker.GetMock<IAniDbProxy>()
                  .Setup(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()))
                  .Returns(new List<Series> { _aniDbSeries });

            Mocker.GetMock<IAniDbProxy>()
                  .Setup(s => s.GetSeriesInfo(200, It.IsAny<Language>()))
                  .Returns(Tuple.Create(_aniDbSeries, new List<Episode>()));
        }

        private void GivenTvdbResults(params Series[] series)
        {
            Mocker.GetMock<ISkyHookProxy>()
                  .Setup(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()))
                  .Returns(new List<Series>(series));
        }

        [Test]
        public void should_get_info_from_skyhook_for_positive_ids()
        {
            Subject.GetSeriesInfo(100, Language.English, SeasonType.Official);

            Mocker.GetMock<ISkyHookProxy>().Verify(s => s.GetSeriesInfo(100, Language.English, SeasonType.Official), Times.Once());
            Mocker.GetMock<IAniDbProxy>().Verify(s => s.GetSeriesInfo(It.IsAny<int>(), It.IsAny<Language>()), Times.Never());
        }

        [Test]
        public void should_get_info_from_anidb_for_negative_ids()
        {
            Subject.GetSeriesInfo(-200, Language.English, SeasonType.Official).Item1.Should().Be(_aniDbSeries);

            Mocker.GetMock<ISkyHookProxy>().Verify(s => s.GetSeriesInfo(It.IsAny<int>(), It.IsAny<Language>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_keep_refreshing_anidb_series_when_disabled()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbEnabled).Returns(false);

            Subject.GetSeriesInfo(-200, Language.English, SeasonType.Official).Item1.Should().Be(_aniDbSeries);
        }

        [Test]
        public void should_not_search_anidb_when_tvdb_has_results()
        {
            GivenTvdbResults(_tvdbSeries);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_tvdbSeries);

            Mocker.GetMock<IAniDbProxy>().Verify(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()), Times.Never());
        }

        [Test]
        public void should_fall_back_to_anidb_when_tvdb_is_empty()
        {
            GivenTvdbResults();

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_aniDbSeries);
        }

        [Test]
        public void should_fall_back_to_anidb_for_titles_containing_colons()
        {
            GivenTvdbResults();

            Subject.SearchForNewSeries("Re:Something", Language.English).Should().Equal(_aniDbSeries);
        }

        [Test]
        public void should_not_search_anidb_when_disabled()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbEnabled).Returns(false);
            GivenTvdbResults();

            Subject.SearchForNewSeries("something", Language.English).Should().BeEmpty();

            Mocker.GetMock<IAniDbProxy>().Verify(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()), Times.Never());
        }

        [Test]
        public void should_append_anidb_results_when_always_search_enabled()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbAlwaysSearch).Returns(true);
            GivenTvdbResults(_tvdbSeries);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_tvdbSeries, _aniDbSeries);
        }

        [Test]
        public void should_only_search_anidb_when_anidb_only()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbOnly).Returns(true);
            GivenTvdbResults(_tvdbSeries);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_aniDbSeries);

            Mocker.GetMock<ISkyHookProxy>().Verify(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()), Times.Never());
        }

        [Test]
        public void should_not_search_anidb_for_tvdb_id_searches()
        {
            GivenTvdbResults();

            Subject.SearchForNewSeries("tvdb:12345", Language.English).Should().BeEmpty();

            Mocker.GetMock<IAniDbProxy>().Verify(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()), Times.Never());
        }

        [TestCase("anidb:200")]
        [TestCase("AniDBid: 200 ")]
        public void should_look_up_anidb_id(string term)
        {
            Subject.SearchForNewSeries(term, Language.English).Should().Equal(_aniDbSeries);

            Mocker.GetMock<ISkyHookProxy>().Verify(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()), Times.Never());
        }

        [Test]
        public void should_return_existing_series_for_anidb_id()
        {
            var existing = new Series { Id = 5, TvdbId = -200, Title = "Existing" };

            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(-200)).Returns(existing);

            Subject.SearchForNewSeries("anidb:200", Language.English).Should().Equal(existing);
        }

        [Test]
        public void should_return_existing_tvdb_series_for_mapped_anidb_result()
        {
            var existing = new Series { Id = 5, TvdbId = 100, Title = "In library" };
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbOnly).Returns(true);
            Mocker.GetMock<IAniDbTvdbMappingService>().Setup(s => s.GetTvdbId(200)).Returns(100);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(100)).Returns(existing);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(existing);
        }

        [Test]
        public void should_return_mapped_existing_series_once()
        {
            var existing = new Series { Id = 5, TvdbId = 100, Title = "In library" };
            var secondSeason = new Series { TvdbId = -201, Title = "From AniDB 2" };
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbOnly).Returns(true);
            Mocker.GetMock<IAniDbProxy>()
                  .Setup(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()))
                  .Returns(new List<Series> { _aniDbSeries, secondSeason });
            Mocker.GetMock<IAniDbTvdbMappingService>().Setup(s => s.GetTvdbId(It.IsIn(200, 201))).Returns(100);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(100)).Returns(existing);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(existing);
        }

        [Test]
        public void should_keep_anidb_result_when_mapped_series_not_in_library()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbOnly).Returns(true);
            Mocker.GetMock<IAniDbTvdbMappingService>().Setup(s => s.GetTvdbId(200)).Returns(100);

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_aniDbSeries);
        }

        [Test]
        public void should_fall_back_to_anidb_when_skyhook_fails()
        {
            Mocker.GetMock<ISkyHookProxy>()
                  .Setup(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()))
                  .Throws(new SkyHookException("down"));

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_aniDbSeries);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_return_tvdb_results_when_anidb_search_fails()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbAlwaysSearch).Returns(true);
            GivenTvdbResults(_tvdbSeries);

            Mocker.GetMock<IAniDbProxy>()
                  .Setup(s => s.SearchForNewSeries(It.IsAny<string>(), It.IsAny<Language>()))
                  .Throws(new AniDbException("banned"));

            Subject.SearchForNewSeries("something", Language.English).Should().Equal(_tvdbSeries);

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}

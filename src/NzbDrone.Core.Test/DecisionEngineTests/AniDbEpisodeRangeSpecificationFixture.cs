using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class AniDbEpisodeRangeSpecificationFixture : CoreTest<AniDbEpisodeRangeSpecification>
    {
        private RemoteEpisode _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            var series = Builder<Series>.CreateNew()
                                        .With(s => s.Id = 371)
                                        .With(s => s.TvdbId = -2001)
                                        .Build();

            var episodes = Enumerable.Range(1, 7)
                                     .Select(i => new Episode { SeriesId = series.Id, SeasonNumber = 1, EpisodeNumber = i, AbsoluteEpisodeNumber = i })
                                     .Append(new Episode { SeriesId = series.Id, SeasonNumber = 0, EpisodeNumber = 20 })
                                     .ToList();

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(series.Id))
                  .Returns(episodes);

            _remoteEpisode = new RemoteEpisode
            {
                Series = series,
                ParsedEpisodeInfo = new ParsedEpisodeInfo
                {
                    SeasonNumbers = [],
                    EpisodeNumbers = [],
                    AbsoluteEpisodeNumbers = []
                },
                Release = new ReleaseInfo { Title = "Kodomo_No_Jikan_1-12_(DVD_x264_AC3)[Loli-pop Subs]" }
            };
        }

        private DownloadSpecDecision Check()
        {
            return Subject.IsSatisfiedBy(_remoteEpisode, new ReleaseDecisionInformation(false, null));
        }

        [Test]
        public void should_reject_absolute_range_past_last_episode()
        {
            _remoteEpisode.ParsedEpisodeInfo.AbsoluteEpisodeNumbers = Enumerable.Range(1, 12).ToArray();

            Check().Accepted.Should().BeFalse();
        }

        [Test]
        public void should_reject_season_one_episode_past_last_episode()
        {
            _remoteEpisode.ParsedEpisodeInfo.SeasonNumbers = [1];
            _remoteEpisode.ParsedEpisodeInfo.EpisodeNumbers = [8];

            Check().Accepted.Should().BeFalse();
        }

        [TestCase(1, 7)]
        [TestCase(3, 3)]
        public void should_accept_range_within_series(int first, int last)
        {
            _remoteEpisode.ParsedEpisodeInfo.AbsoluteEpisodeNumbers = Enumerable.Range(first, last - first + 1).ToArray();

            Check().Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_release_without_episode_numbers()
        {
            _remoteEpisode.ParsedEpisodeInfo.FullSeason = true;
            _remoteEpisode.ParsedEpisodeInfo.SeasonNumbers = [1];

            Check().Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_special()
        {
            _remoteEpisode.ParsedEpisodeInfo.Special = true;
            _remoteEpisode.ParsedEpisodeInfo.SeasonNumbers = [0];
            _remoteEpisode.ParsedEpisodeInfo.EpisodeNumbers = [20];

            Check().Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_tvdb_series()
        {
            _remoteEpisode.Series.TvdbId = 2001;
            _remoteEpisode.ParsedEpisodeInfo.AbsoluteEpisodeNumbers = Enumerable.Range(1, 12).ToArray();

            Check().Accepted.Should().BeTrue();
        }

        [Test]
        public void should_accept_when_series_has_no_episodes_yet()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(new List<Episode>());
            _remoteEpisode.ParsedEpisodeInfo.AbsoluteEpisodeNumbers = [12];

            Check().Accepted.Should().BeTrue();
        }
    }
}

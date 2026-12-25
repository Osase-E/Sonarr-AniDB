using System.Linq;
using NLog;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    // AniDB entries often share a romaji title with an unrelated show (an OVA and a later TV
    // series, say). A release numbered past the entry's last episode belongs to the other show.
    public class AniDbEpisodeRangeSpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IEpisodeService _episodeService;
        private readonly Logger _logger;

        public AniDbEpisodeRangeSpecification(IEpisodeService episodeService, Logger logger)
        {
            _episodeService = episodeService;
            _logger = logger;
        }

        public SpecificationPriority Priority => SpecificationPriority.Default;
        public RejectionType Type => RejectionType.Permanent;

        public virtual DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, ReleaseDecisionInformation information)
        {
            var parsed = subject.ParsedEpisodeInfo;

            if (subject.Series == null || parsed == null || parsed.Special || !AniDbIds.IsAniDbSeriesId(subject.Series.TvdbId))
            {
                return DownloadSpecDecision.Accept();
            }

            var numbers = (parsed.AbsoluteEpisodeNumbers ?? []).ToList();

            if (parsed.SeasonNumbers.Count == 1 && parsed.SeasonNumbers[0] == 1)
            {
                numbers.AddRange(parsed.EpisodeNumbers ?? []);
            }

            if (numbers.Count == 0)
            {
                return DownloadSpecDecision.Accept();
            }

            var regularEpisodes = _episodeService.GetEpisodeBySeries(subject.Series.Id).Where(e => e.SeasonNumber > 0).ToList();

            if (regularEpisodes.Count == 0)
            {
                return DownloadSpecDecision.Accept();
            }

            var lastEpisode = regularEpisodes.Max(e => e.AbsoluteEpisodeNumber ?? e.EpisodeNumber);
            var highest = numbers.Max();

            if (highest > lastEpisode)
            {
                _logger.Debug("Release {0} has episode {1} but {2} has {3} episodes, so it is another show", subject.Release?.Title, highest, subject.Series.Title, lastEpisode);
                return DownloadSpecDecision.Reject(DownloadRejectionReason.EpisodesBeyondSeries, "Release has episode {0} but this AniDB series ends at episode {1}", highest, lastEpisode);
            }

            return DownloadSpecDecision.Accept();
        }
    }
}

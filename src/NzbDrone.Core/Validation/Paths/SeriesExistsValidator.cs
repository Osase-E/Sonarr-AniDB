using System;
using FluentValidation.Validators;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Validation.Paths
{
    public class SeriesExistsValidator : PropertyValidator
    {
        private readonly ISeriesService _seriesService;
        private readonly IAniDbTvdbMappingService _tvdbMappingService;

        public SeriesExistsValidator(ISeriesService seriesService, IAniDbTvdbMappingService tvdbMappingService)
        {
            _seriesService = seriesService;
            _tvdbMappingService = tvdbMappingService;
        }

        protected override string GetDefaultMessageTemplate() => "This series has already been added";

        protected override bool IsValid(PropertyValidatorContext context)
        {
            if (context.PropertyValue == null)
            {
                return true;
            }

            var tvdbId = Convert.ToInt32(context.PropertyValue.ToString());

            var existingTvdbIds = _seriesService.AllSeriesTvdbIds();

            if (existingTvdbIds.ContainsValue(tvdbId))
            {
                return false;
            }

            // An AniDB anime is also a duplicate when it's already in the library as its TheTVDB series
            if (AniDbIds.IsAniDbSeriesId(tvdbId))
            {
                var mappedTvdbId = _tvdbMappingService.GetTvdbId(AniDbIds.ToAid(tvdbId));

                return !(mappedTvdbId.HasValue && existingTvdbIds.ContainsValue(mappedTvdbId.Value));
            }

            return true;
        }
    }
}

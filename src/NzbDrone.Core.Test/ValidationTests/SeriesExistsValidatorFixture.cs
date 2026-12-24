using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Validation.Paths;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ValidationTests
{
    public class SeriesExistsValidatorFixture : CoreTest<SeriesExistsValidator>
    {
        private TestValidator<Series> _validator;

        [SetUp]
        public void Setup()
        {
            _validator = new TestValidator<Series>
                            {
                                v => v.RuleFor(s => s.TvdbId).SetValidator(Subject)
                            };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AllSeriesTvdbIds())
                  .Returns(new Dictionary<int, int> { { 1, 100 }, { 2, -300 } });

            Mocker.GetMock<IAniDbTvdbMappingService>()
                  .Setup(s => s.GetTvdbId(200))
                  .Returns(100);
        }

        [TestCase(100, false)]
        [TestCase(-300, false)]
        [TestCase(-200, false)]
        [TestCase(-201, true)]
        [TestCase(101, true)]
        public void should_detect_existing_series(int tvdbId, bool valid)
        {
            _validator.Validate(new Series { TvdbId = tvdbId }).IsValid.Should().Be(valid);
        }
    }
}

using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbProxyFixture
    {
        [TestCase(0, "1 minute")]
        [TestCase(10, "1 minute")]
        [TestCase(61, "2 minutes")]
        [TestCase(37 * 60, "37 minutes")]
        [TestCase(60 * 60, "1 hour")]
        [TestCase(61 * 60, "1 hour 1 minute")]
        [TestCase(83100, "23 hours 5 minutes")]
        public void should_format_wait_rounding_up_to_minutes(int seconds, string expected)
        {
            AniDbProxy.FormatWait(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
        }

        [Test]
        public void should_treat_negative_wait_as_one_minute()
        {
            AniDbProxy.FormatWait(TimeSpan.FromMinutes(-5)).Should().Be("1 minute");
        }
    }
}

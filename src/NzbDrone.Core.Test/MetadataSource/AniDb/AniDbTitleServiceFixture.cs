using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbTitleServiceFixture : CoreTest<AniDbTitleService>
    {
        private const string TitleXml = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<animetitles>
  <anime aid=""1"">
    <title xml:lang=""x-jat"" type=""main"">Seikai no Monshou</title>
    <title xml:lang=""en"" type=""official"">Crest of the Stars</title>
  </anime>
  <anime aid=""2"">
    <title xml:lang=""x-jat"" type=""main"">Seikai no Senki</title>
    <title xml:lang=""en"" type=""official"">Banner of the Stars</title>
  </anime>
  <anime aid=""3"">
    <title xml:lang=""x-jat"" type=""main"">Re:Kagami</title>
    <title xml:lang=""ja"" type=""official"">é¡ã®æ£®</title>
  </anime>
</animetitles>";

        private string _cachePath;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IAppFolderInfo>().SetupGet(c => c.AppDataFolder).Returns(TempFolder);

            _cachePath = Path.Combine(TempFolder, "AniDB", "anime-titles.xml.gz");
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath));
            File.WriteAllText(_cachePath, TitleXml);

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(_cachePath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(_cachePath)).Returns(DateTime.UtcNow.AddHours(-1));
        }

        [Test]
        public void should_rank_exact_match_first()
        {
            var results = Subject.Search("Banner of the Stars", 10);

            results.First().Key.Should().Be(2);
        }

        [Test]
        public void should_match_partial_titles()
        {
            var results = Subject.Search("seikai", 10);

            results.Select(r => r.Key).Should().BeEquivalentTo(new[] { 1, 2 });
        }

        [Test]
        public void should_match_titles_with_colons()
        {
            Subject.Search("Re:Kagami", 10).Select(r => r.Key).Should().Equal(3);
        }

        [Test]
        public void should_match_non_latin_titles()
        {
            Subject.Search("é¡ã®æ£®", 10).Select(r => r.Key).Should().Equal(3);
        }

        [Test]
        public void should_return_all_titles_for_each_result()
        {
            Subject.Search("Crest of the Stars", 10).First().Should().HaveCount(2);
        }

        [Test]
        public void should_not_download_when_cache_is_fresh()
        {
            Subject.Search("seikai", 10);

            Mocker.GetMock<IHttpClient>().Verify(c => c.Get(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_use_stale_cache_when_download_fails()
        {
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(_cachePath)).Returns(DateTime.UtcNow.AddDays(-3));
            Mocker.GetMock<IHttpClient>().Setup(c => c.Get(It.IsAny<HttpRequest>())).Throws(new System.Net.WebException("offline"));

            Subject.Search("seikai", 10).Should().HaveCount(2);

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}

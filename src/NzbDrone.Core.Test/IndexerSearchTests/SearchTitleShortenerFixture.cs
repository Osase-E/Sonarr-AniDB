using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class SearchTitleShortenerFixture : TestBase
    {
        [TestCase("One Two Three Four Five Six Seven Eight", "One Two Three Four")]
        [TestCase("One Two Three Four", "One Two")]
        [TestCase("Kaede to Suzu The Animation", "Kaede to Suzu")]
        [TestCase("Some Show ~A Long Subtitle~", "Some Show")]
        [TestCase("Some Show: The Movie", "Some Show")]
        [TestCase("Some Show - Extra", "Some Show")]
        [TestCase("Three Word Title", "Three Word")]
        [TestCase("らぶみー 楓と鈴 THE ANIMATION", "らぶみー 楓と鈴")]
        public void should_keep_first_half_of_words(string title, string expected)
        {
            SearchTitleShortener.Shorten(title).Should().Be(expected);
        }

        [TestCase("Naruto")]
        [TestCase("Show Name")]
        [TestCase("Show Name ~")]
        [TestCase("Show Name ~Subtitle~")]
        [TestCase("")]
        [TestCase(null)]
        public void should_not_shorten_below_two_words(string title)
        {
            SearchTitleShortener.Shorten(title).Should().BeNull();
        }
    }
}

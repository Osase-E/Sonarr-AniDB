using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class SearchTitleShortenerFixture : TestBase
    {
        [TestCase("Kaede to Suzu The Animation", "Kaede to Suzu The")]
        [TestCase("Kaede to Suzu The", "Kaede to Suzu")]
        [TestCase("Some Show ~A Long Subtitle~", "Some Show ~A Long")]
        [TestCase("Some Show: The Movie", "Some Show: The")]
        [TestCase("Some Show: The", "Some Show")]
        [TestCase("Some Show - Extra", "Some Show")]
        [TestCase("Show Name ~", null)]
        [TestCase("らぶみー 楓と鈴 THE ANIMATION", "らぶみー 楓と鈴 THE")]
        public void should_drop_last_word(string title, string expected)
        {
            SearchTitleShortener.DropLastWord(title).Should().Be(expected);
        }

        [TestCase("Naruto")]
        [TestCase("Show Name")]
        [TestCase("")]
        [TestCase(null)]
        public void should_not_shorten_below_two_words(string title)
        {
            SearchTitleShortener.DropLastWord(title).Should().BeNull();
        }
    }
}

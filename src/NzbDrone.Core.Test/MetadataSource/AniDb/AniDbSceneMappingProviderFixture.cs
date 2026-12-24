using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.DataAugmentation.Scene;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbSceneMappingProviderFixture
    {
        [Test]
        public void should_map_romaji_and_english_titles_except_series_title()
        {
            var series = new Series { TvdbId = -17071, Title = "Love Me: Kaede and Suzu The Animation" };
            series.CleanTitle = series.Title.CleanSeriesTitle();

            var titles = new[]
            {
                new AniDbTitle { Aid = 17071, Title = "Love Me: Kaede to Suzu The Animation", Type = "main", Language = "x-jat" },
                new AniDbTitle { Aid = 17071, Title = "Love Me: Kaede and Suzu The Animation", Type = "official", Language = "en" },
                new AniDbTitle { Aid = 17071, Title = "らぶみー『楓と鈴』 THE ANIMATION", Type = "official", Language = "ja" },
                new AniDbTitle { Aid = 17071, Title = "Kaede to Suzu", Type = "synonym", Language = "x-jat" },
                new AniDbTitle { Aid = 17071, Title = "LM", Type = "short", Language = "x-jat" }
            };

            var mappings = AniDbSceneMappingProvider.GetMappings(series, titles);

            mappings.Select(m => m.Title).Should().Equal("Love Me: Kaede to Suzu The Animation", "Kaede to Suzu", "らぶみー『楓と鈴』 THE ANIMATION");

            // Japanese titles are for recognising releases only, they search with the series title
            mappings.Select(m => m.SearchTerm).Should().Equal("Love Me: Kaede to Suzu The Animation", "Kaede to Suzu", "Love Me: Kaede and Suzu The Animation");
            mappings.Should().OnlyContain(m => m.TvdbId == -17071 && m.SeasonNumber == -1 && m.SceneSeasonNumber == -1 && m.SceneOrigin == null);
            mappings.Select(m => m.MappingId).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_limit_titles_for_tvdb_series()
        {
            var series = new Series { TvdbId = 473125, Title = "Now That I Can Control Reality With A Mouse Cursor" };
            series.CleanTitle = series.Title.CleanSeriesTitle();

            var titles = Enumerable.Range(1, 6)
                .Select(i => new AniDbTitle { Aid = 19858, Title = $"Mouse Cursor Title {i}", Type = "syn", Language = "x-jat" });

            var mappings = AniDbSceneMappingProvider.GetMappings(series, titles, 3);

            mappings.Should().HaveCount(3);
            mappings.Should().OnlyContain(m => m.TvdbId == 473125 && m.MappingId.StartsWith("anidb-tvdb-473125-"));
        }

        [Test]
        public void should_remove_titles_used_by_other_series()
        {
            var mappings = new List<SceneMapping>
            {
                new SceneMapping { TvdbId = 1, Title = "Shared Title" },
                new SceneMapping { TvdbId = 2, Title = "Shared Title" },
                new SceneMapping { TvdbId = 1, Title = "Taken Elsewhere" },
                new SceneMapping { TvdbId = 1, Title = "Own Alias" },
                new SceneMapping { TvdbId = 1, Title = "Unique Title" }
            };

            var others = new[] { ("takenelsewhere", 3), ("ownalias", 1) }.ToLookup(t => t.Item1, t => t.Item2);

            AniDbSceneMappingProvider.RemoveConflicts(mappings, others)
                .Select(m => m.Title)
                .Should().Equal("Own Alias", "Unique Title");
        }
    }
}

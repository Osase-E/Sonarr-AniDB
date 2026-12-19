namespace NzbDrone.Core.MetadataSource.AniDb
{
    // Series and episodes from AniDB are stored using negative ids in the TvdbId columns.
    // TheTVDB never issues negative ids, so the sign tells us which source a series came from
    // without needing a database migration.
    public static class AniDbIds
    {
        public static bool IsAniDbSeriesId(int tvdbId)
        {
            return tvdbId < 0;
        }

        public static int ToSeriesId(int aid)
        {
            return -aid;
        }

        public static int ToAid(int tvdbId)
        {
            return -tvdbId;
        }

        public static int ToEpisodeId(int eid)
        {
            return -eid;
        }
    }
}

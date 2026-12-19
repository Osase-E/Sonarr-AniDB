// Series added from AniDB are stored with a negative tvdbId (the AniDB id, negated)
export function isAniDbSeries(tvdbId: number) {
  return tvdbId < 0;
}

export default function getSeriesMetadataUrl(tvdbId: number) {
  if (isAniDbSeries(tvdbId)) {
    return `https://anidb.net/anime/${-tvdbId}`;
  }

  return `https://www.thetvdb.com/?tab=series&id=${tvdbId}`;
}

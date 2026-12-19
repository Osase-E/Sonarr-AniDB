# Sonarr + AniDB fallback (unofficial fork)

> This is an unofficial fork of [Sonarr](https://github.com/Sonarr/Sonarr). It is not supported by the Sonarr team, so please don't report problems with it upstream.

Sonarr gets all of its series data from TheTVDB (through Sonarr's SkyHook service), so anime that isn't on TheTVDB can't be added. This fork adds **AniDB as a fallback metadata source**:

- When a search on TheTVDB returns nothing, Sonarr also searches AniDB's title list and shows those results.
- `anidb:<id>` (for example `anidb:1`) in the Add Series search looks up an AniDB id directly.
- Series added from AniDB are added as **Anime** series and keep refreshing from AniDB: episode list, titles, air dates, poster and overview.
- Indexer searches, RSS, grabbing and importing work the same as for any other anime series. Indexers are searched by title, not TVDB id.

## Setup

1. Register an **HTTP API client** on AniDB: log in, then go to *Settings → Client → Add new client* (<https://anidb.net/software/add>). Pick a lowercase name such as `mysonarr` and version `1`. AniDB rejects requests from unregistered clients.
2. In Sonarr, open **Settings → Metadata Source → AniDB**, turn on **Use AniDB as Fallback**, enter the client name and version, and save.
3. Optional:
   - **Always Include AniDB Results** adds AniDB results to every search, not only when TheTVDB returns nothing.
   - **Search AniDB Only** skips TheTVDB, so Add Series only shows AniDB results. This is useful for a separate Sonarr that's only for anime.
   - **Username / Password** can normally stay empty. Restricted (18+) entries load without logging in (tested December 2026). AniDB's HTTP API is plain HTTP, so if you do fill these in, use a password you don't use anywhere else.

## How it works

- AniDB series are stored with a **negative `tvdbId`** (the AniDB id with a minus sign, so AniDB 1234 becomes `-1234`). TheTVDB never uses negative ids, so no database migration is needed, and the database still opens in upstream Sonarr. Upstream Sonarr just can't refresh those series.
- Regular episodes go into season 1, numbered absolutely. AniDB specials (`S1`, `S2`…) go into season 0. Credits, trailers and parodies are skipped.
- AniDB's limits are respected:
  - The title list (`anime-titles.xml.gz`) is downloaded at most once a day and cached in `<AppData>/AniDB/`.
  - Each anime's data is cached for 24 hours in `<AppData>/AniDB/anime/`.
  - API requests are spaced at least 2.5 seconds apart.
  - If AniDB reports a ban, requests pause for 6 hours.
  - If AniDB is unreachable, the cached data is used.
- Search results only load full details (poster, year, overview) for the top 3 matches, to keep the number of API requests down. The rest show the title only until they are added.

The code is in `src/NzbDrone.Core/MetadataSource/AniDb/` and `src/NzbDrone.Core/MetadataSource/MetadataSourceRouter.cs`.

## Running it

**Docker** (builds from source; the config folder is compatible with upstream Sonarr):

```bash
git clone https://github.com/Osase-E/Sonarr-AniDB.git
cd Sonarr-AniDB
docker build -t sonarr-anidb .
docker run -d --name sonarr -p 8989:8989   -v /path/to/config:/config -v /path/to/tv:/tv -v /path/to/downloads:/downloads   sonarr-anidb
```

Or with Docker Compose, see [`docker-compose.anidb.yml`](docker-compose.anidb.yml).

Back up your existing Sonarr config folder before switching an existing install over. Leave Sonarr's automatic updates off (*Settings → General → Updates*). Otherwise it could replace this build with upstream Sonarr, and AniDB series would stop refreshing.

**From source:**

```bash
yarn install && yarn build
dotnet build src/Sonarr.sln -p:WarningsNotAsErrors=NU1903
# run _output/net10.0/Sonarr.Console(.exe) after copying _output/UI next to it
```

---

# <img width="24px" src="./Logo/256.png" alt="Sonarr"></img> Sonarr

[![Translated](https://translate.servarr.com/widget/servarr/sonarr/svg-badge.svg)](https://translate.servarr.com/engage/servarr/)
[![Backers on Open Collective](https://opencollective.com/Sonarr/backers/badge.svg)](#backers)
[![Sponsors on Open Collective](https://opencollective.com/Sonarr/sponsors/badge.svg)](#sponsors)
[![Mega Sponsors on Open Collective](https://opencollective.com/Sonarr/megasponsors/badge.svg)](#mega-sponsors)

Sonarr is a PVR for Usenet and BitTorrent users. It can monitor multiple RSS feeds for new episodes of your favorite shows and will grab, sort and rename them. It can also be configured to automatically upgrade the quality of files already downloaded when a better quality format becomes available.

## Getting Started

- [Download/Installation](https://sonarr.tv/#downloads-v3)
- [FAQ](https://wiki.servarr.com/sonarr/faq)
- [Wiki](https://wiki.servarr.com/Sonarr)
- [API Documentation](https://sonarr.tv/docs/api)
- [Donate](https://sonarr.tv/donate)

## Support

Note: GitHub Issues are for Bugs and Feature Requests Only

- [Forums](https://forums.sonarr.tv/)
- [Discord](https://discord.gg/M6BvZn5)
- [GitHub - Bugs and Feature Requests Only](https://github.com/Sonarr/Sonarr/issues)
- [IRC](https://web.libera.chat/?channels=#sonarr)
- [Reddit](https://www.reddit.com/r/sonarr)
- [Wiki](https://wiki.servarr.com/sonarr)

## Features

### Current Features

- Support for major platforms: Windows, Linux, macOS, Raspberry Pi, etc.
- Automatically detects new episodes
- Can scan your existing library and download any missing episodes
- Can watch for better quality of the episodes you already have and do an automatic upgrade. _eg. from DVD to Blu-Ray_
- Automatic failed download handling will try another release if one fails
- Manual search so you can pick any release or to see why a release was not downloaded automatically
- Fully configurable episode renaming
- Full integration with SABnzbd and NZBGet
- Full integration with Kodi, Plex (notification, library update, metadata)
- Full support for specials and multi-episode releases
- And a beautiful UI

## Contributing

### Development

This project exists thanks to all the people who contribute. [Contribute](CONTRIBUTING.md).

<a href="https://github.com/Sonarr/Sonarr/graphs/contributors"><img src="https://opencollective.com/Sonarr/contributors.svg?width=890&button=false" /></a>

### Supporters

This project would not be possible without the support of our users and software providers.
[**Become a sponsor or backer**](https://opencollective.com/sonarr) to help us out!

#### Mega Sponsors

[![Sponsors](https://opencollective.com/sonarr/tiers/mega-sponsor.svg?width=890)](https://opencollective.com/sonarr/contribute/mega-sponsor-21443/checkout)

#### Sponsors

[![Flexible Sponsors](https://opencollective.com/sonarr/sponsors.svg?width=890)](https://opencollective.com/sonarr/contribute/sponsor-21457/checkout)

#### Backers

[![Backers](https://opencollective.com/sonarr/backers.svg?width=890)](https://opencollective.com/sonarr/contribute/backer-21442/checkout)

#### JetBrains

Thank you to [<img src="https://resources.jetbrains.com/storage/products/company/brand/logos/jetbrains.png" alt="JetBrains" width="96">](http://www.jetbrains.com/) for providing us with free licenses to their great tools

[<img src="https://resources.jetbrains.com/storage/products/company/brand/logos/TeamCity.png" alt="TeamCity" width="64">](http://www.jetbrains.com/teamcity/)

[<img src="https://resources.jetbrains.com/storage/products/company/brand/logos/ReSharper.png" alt="ReSharper" width="64">](http://www.jetbrains.com/resharper/)

[<img src="https://resources.jetbrains.com/storage/products/company/brand/logos/dotTrace.png" alt="dotTrace" width="64">](http://www.jetbrains.com/dottrace/)

[<img src="https://resources.jetbrains.com/storage/products/company/brand/logos/Rider.png" alt="Rider" width="64">](http://www.jetbrains.com/rider/)

### Licenses

- [GNU GPL v3](http://www.gnu.org/licenses/gpl.html)
- Copyright 2010-2025

# Sonarr with AniDB fallback - builds the UI and backend from source.
#
#   docker build -t sonarr-anidb .
#   docker run -d -p 8989:8989 -v /path/to/config:/config -v /path/to/tv:/tv sonarr-anidb

# ---- UI ----
FROM --platform=$BUILDPLATFORM node:22-bookworm AS ui
WORKDIR /build
COPY package.json yarn.lock .yarnrc tsconfig.json vite.config.ts ./
RUN yarn install --frozen-lockfile --network-timeout 600000
COPY frontend ./frontend
COPY src/NzbDrone.Core/Localization ./src/NzbDrone.Core/Localization
RUN yarn build

# ---- Backend ----
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
ARG TARGETARCH
WORKDIR /build
COPY . .
# The SDK in the image may be a newer patch/band than the one pinned upstream
RUN rm -f global.json && \
    case "$TARGETARCH" in \
      arm64) RID=linux-arm64 ;; \
      *) RID=linux-x64 ;; \
    esac && \
    dotnet msbuild -restore src/Sonarr.sln \
      -p:SelfContained=true -p:Configuration=Release -p:Platform=Posix \
      -p:RuntimeIdentifiers=$RID -p:EnableWindowsTargeting=true \
      -p:WarningsNotAsErrors=NU1903 -t:PublishAllRids && \
    mkdir -p /app && \
    cp -r _output/net10.0/$RID/publish/. /app/ && \
    rm -f /app/Sonarr.Windows.* /app/ServiceInstall.* /app/ServiceUninstall.*

# ---- Runtime ----
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0
RUN apt-get update && \
    apt-get install -y --no-install-recommends ca-certificates tzdata libmediainfo0v5 \
      $(apt-cache search --names-only '^libicu[0-9]+$' | cut -d' ' -f1 | head -n1) && \
    rm -rf /var/lib/apt/lists/*

COPY --from=backend /app /app
COPY --from=ui /build/_output/UI /app/UI

ENV XDG_CONFIG_HOME=/config
VOLUME ["/config"]
EXPOSE 8989
ENTRYPOINT ["/app/Sonarr", "-nobrowser", "-data=/config"]

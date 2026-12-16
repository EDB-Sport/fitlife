# MembershipService image (docs/TECHNICAL_REFERENCE.md section 8). Build from the repo root:
#   docker build -f src/MembershipService/Dockerfile .
# A new service copies this file and replaces MembershipService (docs/ADDING_A_SERVICE.md).

# SDK patch pinned to match global.json (#47); MCR has no 10.0.203-alpine tag, so the Alpine version is in the tag
FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build
WORKDIR /app

# Restore first, from the project files only, so a code change keeps this layer cached (#357; tools/ci/check-dockerfile-restore-order.sh).
# The build props and the analyzer project come first because every project imports them. Every lib's project and
# lock file is copied, referenced or not, so a new reference needs no change here (#788).
COPY global.json Directory.Build.props Directory.Build.targets Directory.Packages.props ./
COPY tools/Analyzers/Team.Analyzers/Team.Analyzers.csproj tools/Analyzers/Team.Analyzers/packages.lock.json tools/Analyzers/Team.Analyzers/
COPY libs/FitLife.Authentication/FitLife.Authentication.csproj libs/FitLife.Authentication/packages.lock.json libs/FitLife.Authentication/
COPY libs/FitLife.Configuration/FitLife.Configuration.csproj libs/FitLife.Configuration/packages.lock.json libs/FitLife.Configuration/
COPY libs/FitLife.Correlation/FitLife.Correlation.csproj libs/FitLife.Correlation/packages.lock.json libs/FitLife.Correlation/
COPY libs/FitLife.Health/FitLife.Health.csproj libs/FitLife.Health/packages.lock.json libs/FitLife.Health/
COPY libs/FitLife.OpenApi/FitLife.OpenApi.csproj libs/FitLife.OpenApi/packages.lock.json libs/FitLife.OpenApi/
COPY libs/FitLife.Messaging/FitLife.Messaging.csproj libs/FitLife.Messaging/packages.lock.json libs/FitLife.Messaging/
COPY src/MembershipService/MembershipService.csproj src/MembershipService/packages.lock.json src/MembershipService/
# The BuildKit cache mount (#374) keeps the downloaded packages across builds, so a changed project file or lock file
# doesn't download them again. The publish below mounts the same cache: a mount is only visible in the RUN that declares it.
# The id is this service's own and the mount is locked: compose builds the images side by side, and restores that write
# into one shared mount tread on each other's temp files and fail (#673).
RUN --mount=type=cache,id=nuget-MembershipService,target=/root/.nuget/packages,sharing=locked dotnet restore src/MembershipService/MembershipService.csproj --locked-mode

# The reviewed rule files, so the image is built with the same rules, package versions and analyzers as CI,
# then the shared code (correlation ID, nlog.config) and the service
# Only the analyzer project is copied, not its tests: a change to a test keeps this layer and the build after it cached (#673).
COPY .editorconfig .globalconfig BannedSymbols.txt SonarLint.xml GLOSSARY.md ./
COPY tools/Analyzers/Team.Analyzers/ tools/Analyzers/Team.Analyzers/
COPY libs/ libs/
COPY src/MembershipService/ src/MembershipService/

# The packages are only in the cache mount, not in a layer, and BuildKit drops a mount nobody used for 48 hours (its default garbage
# collection) long before the cached restore layer above. publish --no-restore would then fail with NETSDK1064, so the restore
# runs again here: with the packages in the mount it does nothing, without them it downloads them (#673).
RUN --mount=type=cache,id=nuget-MembershipService,target=/root/.nuget/packages,sharing=locked \
    dotnet restore src/MembershipService/MembershipService.csproj --locked-mode && \
    dotnet publish src/MembershipService/MembershipService.csproj -c Release -o /app/publish --no-restore

# The newest 10.0 runtime patch, not the pinned SDK's 10.0.7: Trivy fails the release on 10.0.7's CVEs (#25)
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24 AS runtime
WORKDIR /app
# CVE-2026-124709 (#1013) and CVE-2026-140044 (#1242): the base image has openssl 3.5.9-r0 (libcrypto3, libssl3) and
# busybox 1.37.0-r31; the fixes are 3.5.9-r2 and 1.37.0-r32. Remove this line when the image-scan is green without it,
# i.e. when the pinned aspnet tag above ships both fixes or later.
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
# Europe/Copenhagen for today's Danish date (#1295, DanishDate in libs/FitLife.Health): Alpine has no time zone data
# without tzdata, and joining answered 500 in the compose stack. As NotificationService's image (#1065).
# The version follows the image's Alpine repo; a pinned patch would break the build when that repo moves on (DL3018).
# hadolint ignore=DL3018
RUN apk add --no-cache tzdata
COPY --from=build /app/publish .

# Azure overrides the port with ASPNETCORE_HTTP_PORTS (section 9a)
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "MembershipService.dll"]

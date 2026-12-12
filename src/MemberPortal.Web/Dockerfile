# Multi-stage Dockerfile for MemberPortal.Web (.NET 10 on Alpine)
# SDK patch pinned to match global.json (#47); MCR has no 10.0.203-alpine tag, so the Alpine version is in the tag
FROM mcr.microsoft.com/dotnet/sdk:10.0.203-alpine3.23 AS build
WORKDIR /app

# Copy root configuration, analyzers and build rules
COPY global.json .
COPY Directory.Build.props .
COPY Directory.Build.targets .
COPY Directory.Packages.props .
COPY .editorconfig .
COPY BannedSymbols.txt .
COPY SonarLint.xml .
COPY .globalconfig .
COPY GLOSSARY.md .
COPY tools/Analyzers/Team.Analyzers/ tools/Analyzers/Team.Analyzers/

# Shared code (correlation ID, nlog.config)
COPY libs/ libs/

# Copy the project, then restore and publish. The whole folder is needed for restore: the Web SDK adds
# an implicit package (Microsoft.AspNetCore.App.Internal.Assets) only when it sees the project's assets,
# and the lock file must match, so restore can't run before the source is copied (#357). The BuildKit cache
# mount (#374) keeps the downloaded packages across builds, so a code change doesn't download them again. The
# publish mounts the same cache: a mount is only visible in the RUN that declares it.
# .dockerignore keeps the host's bin/ and obj/ out.
COPY src/MemberPortal.Web/ src/MemberPortal.Web/
RUN --mount=type=cache,target=/root/.nuget/packages dotnet restore src/MemberPortal.Web/MemberPortal.Web.csproj --locked-mode
WORKDIR /app/src/MemberPortal.Web
RUN --mount=type=cache,target=/root/.nuget/packages dotnet publish -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-alpine3.24 AS runtime
WORKDIR /app
# CVE-2026-124709 (#1013) and CVE-2026-140044 (#1242): the base image has openssl 3.5.9-r0 (libcrypto3, libssl3) and
# busybox 1.37.0-r31; the fixes are 3.5.9-r2 and 1.37.0-r32. Remove this line when the image-scan is green without it,
# i.e. when the pinned aspnet tag above ships both fixes or later.
RUN apk upgrade --no-cache busybox libcrypto3 libssl3
# Europe/Copenhagen: every time the portal shows is Danish time (#1336, DanishTime): Alpine has no time zone data without
# tzdata. As MembershipService's, BookingService's and NotificationService's images (#1295, #1296, #1065).
# The version follows the image's Alpine repo; a pinned patch would break the build when that repo moves on (DL3018).
# hadolint ignore=DL3018
RUN apk add --no-cache tzdata
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "MemberPortal.Web.dll"]

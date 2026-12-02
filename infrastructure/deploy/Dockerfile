# Shiva DevOps Manager — production image (API + worker in one image, selected by the command).
# Build from the infrastructure/ folder:  docker build -f deploy/Dockerfile -t sdm:local .
FROM node:22-bookworm-slim AS web
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props NuGet.Config Shiva.DevOps.slnx ./
COPY src/ src/
COPY --from=web /src/src/Shiva.DevOps.Api/wwwroot/ src/Shiva.DevOps.Api/wwwroot/
RUN dotnet publish src/Shiva.DevOps.Api -c Release -o /out/api --nologo \
 && dotnet publish src/Shiva.DevOps.Worker -c Release -o /out/worker --nologo

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# git: workspaces, mirrors and delivery. The .NET SDK is needed by the scripted agent's restore/build/test commands.
RUN apt-get update && apt-get install -y --no-install-recommends git ca-certificates && rm -rf /var/lib/apt/lists/*
COPY --from=build /usr/share/dotnet/sdk /usr/share/dotnet/sdk
COPY --from=build /usr/share/dotnet/sdk-manifests /usr/share/dotnet/sdk-manifests
COPY --from=build /usr/share/dotnet/templates /usr/share/dotnet/templates
COPY --from=build /out/ /app/
RUN groupadd --system --gid 10001 sdm && useradd --system --uid 10001 --gid sdm --home-dir /var/lib/sdm --create-home sdm \
 && mkdir -p /var/lib/sdm/mirrors /var/lib/sdm/workspaces /var/lib/sdm/scripts /var/lib/sdm/keys && chown -R sdm:sdm /var/lib/sdm
USER sdm
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    Workspace__MirrorRoot=/var/lib/sdm/mirrors Workspace__ScratchRoot=/var/lib/sdm/workspaces Agent__ScriptRoot=/var/lib/sdm/scripts
WORKDIR /app/api
ENTRYPOINT ["dotnet"]
CMD ["/app/api/Shiva.DevOps.Api.dll"]

# Production image for Shiva Assist Mollie iDEAL Unlock API on the STRATO VPS.
# Build from the repository root:
#   docker build -f sites/vps-hosting/unlock-api.Dockerfile -t shiva-web/unlock-api:latest .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY products/shiva-assist/Directory.Build.props products/shiva-assist/
COPY products/shiva-assist/src/ShivaAssist.Core/ products/shiva-assist/src/ShivaAssist.Core/
COPY products/shiva-assist/src/ShivaAssist.UnlockApi/ products/shiva-assist/src/ShivaAssist.UnlockApi/
RUN dotnet publish products/shiva-assist/src/ShivaAssist.UnlockApi/ShivaAssist.UnlockApi.csproj \
    -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build --chown=app:app /app ./
ENV ASPNETCORE_URLS=http://+:8080
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "ShivaAssist.UnlockApi.dll"]

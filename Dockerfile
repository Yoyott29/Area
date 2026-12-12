# Image of the AREA server (server/src/Area.Api), built by docker-compose.yml from the
# repository root. .dockerignore sends only server/ to the build.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, one COPY per project: the restore layer stays cached until a project file
# changes, so a code-only change goes straight to publish. The price is that the list below is the
# whole truth about the solution, so a new project has to be added here. CI compares it against
# server/src, because the alternative is a build that passes every test and dies at
# "docker compose up".
COPY server/Directory.Build.props server/
COPY server/src/Area.Abstractions/Area.Abstractions.csproj server/src/Area.Abstractions/
COPY server/src/Area.Core/Area.Core.csproj server/src/Area.Core/
COPY server/src/Area.Infrastructure/Area.Infrastructure.csproj server/src/Area.Infrastructure/
COPY server/src/Area.Engine/Area.Engine.csproj server/src/Area.Engine/
COPY server/src/Area.Connectors.GitHub/Area.Connectors.GitHub.csproj server/src/Area.Connectors.GitHub/
COPY server/src/Area.Connectors.Discord/Area.Connectors.Discord.csproj server/src/Area.Connectors.Discord/
COPY server/src/Area.Connectors.Timer/Area.Connectors.Timer.csproj server/src/Area.Connectors.Timer/
COPY server/src/Area.Connectors.Ntfy/Area.Connectors.Ntfy.csproj server/src/Area.Connectors.Ntfy/
COPY server/src/Area.Connectors.Gmail/Area.Connectors.Gmail.csproj server/src/Area.Connectors.Gmail/
COPY server/src/Area.Api/Area.Api.csproj server/src/Area.Api/
RUN dotnet restore server/src/Area.Api/Area.Api.csproj

COPY server/src/ server/src/
RUN dotnet publish server/src/Area.Api/Area.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0

# wget is only there for the compose healthcheck: the runtime image ships no HTTP client.
# libgssapi-krb5-2 is what Npgsql tries to dlopen on the first connection of a pool; without
# it the server logs a shared-object error on every start even though Npgsql then falls back.
RUN apt-get update \
    && apt-get install -y --no-install-recommends wget libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .

# A container runs the dll directly, so launchSettings.json does not apply: the port is set here.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Non-root user that the .NET images ship (uid 1654).
USER $APP_UID
ENTRYPOINT ["dotnet", "Area.Api.dll"]

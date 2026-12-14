# Image of the AREA server (src/server/src/Area.Api), built by docker-compose.yml with
# src/server as the build context. .dockerignore sends only Directory.Build.props and src/.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /server

# Project files first, one COPY per project: the restore layer stays cached until a project file
# changes, so a code-only change goes straight to publish. The price is that the list below is the
# whole truth about the solution, so a new project has to be added here. CI compares it against
# src/server/src, because the alternative is a build that passes every test and dies at
# "docker compose up".
COPY Directory.Build.props ./
COPY src/Area.Abstractions/Area.Abstractions.csproj src/Area.Abstractions/
COPY src/Area.Core/Area.Core.csproj src/Area.Core/
COPY src/Area.Infrastructure/Area.Infrastructure.csproj src/Area.Infrastructure/
COPY src/Area.Engine/Area.Engine.csproj src/Area.Engine/
COPY src/Area.Connectors.GitHub/Area.Connectors.GitHub.csproj src/Area.Connectors.GitHub/
COPY src/Area.Connectors.Discord/Area.Connectors.Discord.csproj src/Area.Connectors.Discord/
COPY src/Area.Connectors.Timer/Area.Connectors.Timer.csproj src/Area.Connectors.Timer/
COPY src/Area.Connectors.Ntfy/Area.Connectors.Ntfy.csproj src/Area.Connectors.Ntfy/
COPY src/Area.Connectors.Gmail/Area.Connectors.Gmail.csproj src/Area.Connectors.Gmail/
COPY src/Area.Api/Area.Api.csproj src/Area.Api/
# Area.DemoIdp is not referenced by Area.Api: it is the demo OAuth2 provider the compose "idp" service
# builds on its own. It is listed here because the CI step "The image definition lists every project"
# compares this list against src/server/src, and because a stale list is what turns "docker compose up"
# into NETSDK1004.
COPY src/Area.DemoIdp/Area.DemoIdp.csproj src/Area.DemoIdp/
RUN dotnet restore src/Area.Api/Area.Api.csproj

COPY src/ src/
RUN dotnet publish src/Area.Api/Area.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false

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

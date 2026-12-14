# Image of the demo identity provider (src/server/src/Area.DemoIdp), built by docker-compose.yml with
# src/server as the build context, exactly like the server image, so the same .dockerignore applies.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /server

# Project file first: the restore layer stays cached until it changes. This project references
# nothing else of the solution and no package, so it is the only project file there is to copy.
COPY Directory.Build.props ./
COPY src/Area.DemoIdp/Area.DemoIdp.csproj src/Area.DemoIdp/
RUN dotnet restore src/Area.DemoIdp/Area.DemoIdp.csproj

COPY src/Area.DemoIdp/ src/Area.DemoIdp/
RUN dotnet publish src/Area.DemoIdp/Area.DemoIdp.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0

# wget is only there for the compose healthcheck: the runtime image ships no HTTP client.
RUN apt-get update \
    && apt-get install -y --no-install-recommends wget \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .

# A container runs the dll directly, so launchSettings.json does not apply: the port is set here.
ENV ASPNETCORE_HTTP_PORTS=8090
EXPOSE 8090

# Non-root user that the .NET images ship (uid 1654).
USER $APP_UID
ENTRYPOINT ["dotnet", "Area.DemoIdp.dll"]

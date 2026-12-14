# AREA

AREA connects services: when an **action** happens in one service (for example a new GitHub issue), AREA runs **reactions** in other services (for example a Discord message and a phone notification), even when nobody is logged in.

Epitech project, team of four. **Status: MVP.** The API (accounts, automations, run history), the engine (scheduler, condition, reactions, retries), the web client and the Android app exist; OAuth2 service connections are in progress. The catalogue has 5 services: Timer, GitHub, Discord, ntfy and Gmail.

- [Run AREA on a clean machine](#run-area-on-a-clean-machine)
- [Repository layout](#repository-layout)

## Stack

| Layer | Choice | Why (details in [technical choices](documentation/AREA/src/routes/developer/technical-choices/+page.svelte)) |
| --- | --- | --- |
| Server | ASP.NET Core 10 (C#) | Built-in security and background jobs, already known by the team |
| Database | PostgreSQL 19 | Unique constraints against duplicate runs, `jsonb` for workflows |
| Web client | SvelteKit + Svelte 5 + JavaScript + Paraglide | Shared components, French and English interface |
| Mobile client | Flutter (Android `.apk`) | One codebase, simplest path for a team new to mobile |
| Launch | Docker Compose | One command starts everything |

## Run AREA on a clean machine

Everything runs in Docker: you do **not** need .NET, Node.js, Flutter or PostgreSQL on your machine.

### 1. Install the prerequisites

| Tool | Why | Where to get it | Check |
| --- | --- | --- | --- |
| Git | Clone the repository | <https://git-scm.com/downloads> (Linux: `sudo apt install git` or your distribution's package) | `git --version` |
| Docker Engine with the Compose v2 plugin | Builds and runs every part | Linux: <https://docs.docker.com/engine/install/> then <https://docs.docker.com/engine/install/linux-postinstall/> (run Docker without `sudo`). Windows and macOS: Docker Desktop, <https://docs.docker.com/desktop/> (on Windows, with the WSL 2 backend) | `docker compose version` prints v2.x |
| OpenSSL (optional) | Generate your own secret keys | Preinstalled on Linux and macOS; on Windows it comes with Git Bash | `openssl version` |

Plan for **about 10 GB of free disk space** (server, web and database images; the Android build image alone takes several GB) and a working internet connection for the first build.

Ports used on your machine: **8080** (API), **8081** (web client) and **8082** (Android app download, only with the mobile profile). Free them first: `sudo ss -ltnp | grep 808` shows what uses them.

### 2. Get the code

```bash
git clone git@github.com:Yoyott29/Area.git     # or the HTTPS URL of the repository
cd Area
```

### 3. Create your `.env`

```bash
cp .env.example .env
```

The values shipped in `.env.example` work as they are on your own machine; its comments explain each variable. Before a demo, fill in `GITHUB_TOKEN` with a token created at <https://github.com/settings/personal-access-tokens/new> (public repositories, read-only, no permission): without it GitHub allows only 60 requests per hour for the whole stack.

`.env` is ignored by Git: never commit it.

### 4. Start the stack

```bash
docker compose up --build                     # database + API (8080) + web client (8081)
docker compose --profile mobile up --build    # the same, plus the Android app (8082)
```

The first build downloads the base images and takes several minutes; the Android build takes the longest. Later starts reuse the cache. Add `-d` to run in the background.

### 5. Check that it works

```bash
curl localhost:8080/health       # {"status":"healthy","dependencies":{"database":"up",...}}
curl localhost:8080/about.json   # the services, actions and reactions
```

| URL | What |
| --- | --- |
| <http://localhost:8081> | Web client: create an account, build an automation, follow its runs |
| <http://localhost:8080/openapi.json> | OpenAPI description of the API |
| <http://localhost:8080/about.json> | Catalogue of services, actions and reactions |
| <http://localhost:8080/health> | State of the server and its dependencies (`503` when one is down) |
| <http://localhost:8082/client.apk> | Android app (with `--profile mobile`) |

For the guided browser walkthrough, see [src/web-client/DEMO.md](src/web-client/DEMO.md).

### 6. Install the Android app

1. Phone and computer on the **same network**. Some networks and phone hotspots block traffic between devices; the phone's own hotspot works.
2. Find the computer's address: `hostname -I | awk '{print $1}'` on Linux, `ipconfig getifaddr en0` on macOS, `ipconfig` on Windows.
3. On the phone, open `http://<computer-ip>:8082/client.apk`, download it and allow the installation.
4. In the app, enter the server address `http://<computer-ip>:8080`, then create an account or log in.

### 7. Stop

```bash
docker compose down        # stop and remove the containers, keep the data
docker compose down -v     # also delete the database volume (every account and automation)
```

## Repository layout

```text
server/                    ASP.NET Core API, engine, connectors and their tests
src/web-client/            SvelteKit web client (JavaScript, French and English)
mobile/                    Flutter Android app: README.md (develop, build), DEMO.md (demo script), DOC.md (progress)
documentation/AREA/        documentation site: architecture, decision records, roadmap, sprints
documentation/security/    evidence notes of the security features
explorations/              Plan-milestone experiments (not the product)
Dockerfile                 server image
docker-compose.yml         the whole stack
.env.example               configuration template
start.sh                   development launcher
HOWTOCONTRIBUTE.md         commit norm, branches, pull requests, adding a connector
```

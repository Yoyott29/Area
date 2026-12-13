# AREA

AREA connects services: when an **action** happens in one service (for example a new GitHub issue), AREA runs **reactions** in other services (for example a Discord message and a phone notification), even when nobody is logged in.

Epitech project, team of four. **Status: MVP.** The API (accounts, automations, run history), the engine (scheduler, condition, reactions, retries), the web client, the Android app and OAuth2 service connections exist. The catalogue has 5 services: Timer, GitHub, Discord, ntfy and Gmail.

- [Run AREA on a clean machine](#run-area-on-a-clean-machine)
- [Configuration: the `.env` file](#configuration-the-env-file)
- [Where to get each credential](#where-to-get-each-credential)
- [Try the demo workflow](#try-the-demo-workflow)
- [How the stack works](#how-the-stack-works)
- [Troubleshooting](#troubleshooting)
- [Develop without Docker](#develop-without-docker)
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

Ports used on your machine: **8080** (API), **8081** (web client) and **8082** (Android app download, only with the mobile profile). Free them first or see [Troubleshooting](#troubleshooting).

### 2. Get the code

```bash
git clone git@github.com:Yoyott29/Area.git     # or the HTTPS URL of the repository
cd Area
```

### 3. Create your `.env`

```bash
cp .env.example .env
```

The values shipped in `.env.example` work as they are on your own machine. The section [Configuration](#configuration-the-env-file) explains each one. Before a demo, at least fill in `GITHUB_TOKEN` (see [Where to get each credential](#where-to-get-each-credential)).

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

## Configuration: the `.env` file

`docker-compose.yml` reads every variable from `.env`. The comments in [`.env.example`](.env.example) give the same information.

| Variable | Required | What it does | Default in `.env.example` |
| --- | --- | --- | --- |
| `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` | Yes | Database account, created at the first start of the database volume. The server builds its connection string from the same values. Changing them later needs `docker compose down -v`, which wipes the data. | `area` / `change-me` / `area` |
| `TOKEN_ENCRYPTION_KEY` | Yes | Encrypts the OAuth tokens of connected services in the database (AES-256-GCM). Compose refuses to start without it. It must decode to exactly 32 bytes. Losing or changing it forces every user to reconnect their services. | A demo key |
| `JWT_SECRET` | Recommended | Signs the login tokens, at least 32 bytes. Empty: a random key at each start, so **every restart logs everyone out**. | A demo key |
| `GITHUB_TOKEN` | Recommended | Authenticates the calls to the GitHub API. Empty: GitHub allows **60 requests per hour** for the whole stack, which one workflow polling every minute uses up; the trigger then fails with "GitHub asked to slow down". | Empty |
| `PUBLIC_API_URL` | Yes | API address as seen by the **browser**, written into the web client at build time. Rebuild the web image after a change. | `http://localhost:8080` |
| `CORS_ALLOWED_ORIGINS` | Yes | Web addresses allowed to call the API from a browser, comma-separated. | `localhost:8081`, `127.0.0.1:8081`, `localhost:5173` |
| `NTFY_SERVER` | No | ntfy server used by the `ntfy.send_notification` reaction. | `https://ntfy.sh` |
| `GOOGLE_OAUTH_CLIENT_ID`, `GOOGLE_OAUTH_CLIENT_SECRET`, `GOOGLE_OAUTH_REDIRECT_URI` | No | Turn on the Google OAuth2 provider used to connect Gmail. Fill the three together or none. | Empty (no provider) |
| `GMAIL_ACCESS_TOKEN` | No | Fallback Gmail token when no account is connected. Empty: the `gmail.*` nodes fail with `no_credentials`. | Empty |
| `APK_PORT` | No | Port of the Android app download. | `8082` |

**On a machine other people can reach**, replace the demo values: they are published in the repository.

```bash
openssl rand -base64 32    # TOKEN_ENCRYPTION_KEY
openssl rand -base64 48    # JWT_SECRET
openssl rand -hex 16       # POSTGRES_PASSWORD (before the first start)
```

**To use the web client from another computer**, set `PUBLIC_API_URL=http://<docker-host-ip>:8080`, add `http://<docker-host-ip>:8081` to `CORS_ALLOWED_ORIGINS`, then run `docker compose up --build` again.

## Where to get each credential

Only `GITHUB_TOKEN` goes in `.env` for the demo. The Discord webhook and the ntfy topic are parameters of an automation: you type them when you create it, they never go in the repository.

### GitHub token (`GITHUB_TOKEN`)

1. Go to <https://github.com/settings/personal-access-tokens/new> (fine-grained token).
2. Give it a name and an expiration date. **Repository access: Public repositories (read-only)**. Leave every permission at "No access".
3. Generate it, copy it into `.env` as `GITHUB_TOKEN=github_pat_...`, then restart the stack.

A classic token with no scope (<https://github.com/settings/tokens>) works too. Either one only reads public repositories.

### Discord webhook (`discord.send_webhook_message` reaction)

1. In Discord, open the settings of the target channel: **Edit Channel → Integrations → Webhooks → New Webhook**.
2. Choose its name, then **Copy Webhook URL** (`https://discord.com/api/webhooks/...`).
3. Paste it in the `webhook_url` parameter of the reaction. Anyone holding this URL can post in the channel: keep it private.

You need the "Manage Webhooks" permission on the server. Your own test server works.

### ntfy topic (`ntfy.send_notification` reaction)

1. Install the ntfy app on the phone: <https://ntfy.sh> (Google Play, F-Droid or the App Store). No account is needed.
2. Pick a topic name nobody can guess, for example `echo "area-$(openssl rand -hex 8)"`, and subscribe to it in the app.
3. Use the same name in the `topic` parameter of the reaction.

To use your own ntfy server, set `NTFY_SERVER` in `.env`.

### Google OAuth2 client (Gmail connection, optional)

1. Open <https://console.cloud.google.com/>, create a project.
2. **APIs & Services → Library**: enable the **Gmail API**.
3. **APIs & Services → OAuth consent screen**: user type "External", fill in the app name and your email, and add your own Google account as a **test user**.
4. **APIs & Services → Credentials → Create credentials → OAuth client ID**, type **Web application**. Under "Authorized redirect URIs", add `http://localhost:8080/connections/callback` (the server address as the browser reaches it, followed by `/connections/callback`).
5. Copy the client ID and secret into `.env`:

   ```env
   GOOGLE_OAUTH_CLIENT_ID=...apps.googleusercontent.com
   GOOGLE_OAUTH_CLIENT_SECRET=...
   GOOGLE_OAUTH_REDIRECT_URI=http://localhost:8080/connections/callback
   ```

6. Restart the stack. `GET /connections/gmail/start` (logged in) then returns the Google authorization URL, and the callback stores the encrypted tokens.

The Gmail service is optional: the demo workflow does not need it.

## Try the demo workflow

The MVP workflow: **a new issue on a public GitHub repository posts a Discord message and, only if its title contains `urgent`, also sends an ntfy push notification** (1 trigger, 2 reactions, 1 condition).

Prepare a public GitHub repository with issues enabled, a Discord webhook, an ntfy topic and `GITHUB_TOKEN` in `.env` (see above), then follow the step-by-step script in [mobile/DEMO.md](mobile/DEMO.md). It creates the workflow with `python3 mobile/create_demo_workflow.py` and follows it from the Android app.

From the web client, the builder at <http://localhost:8081/builder> creates the same kind of workflow: choose the trigger (`github.new_issue`), add the condition (issue title contains `urgent`), then the reactions. The list at <http://localhost:8081/automations> switches automations on or off and shows their runs.

Exact node names, parameters and outputs: <http://localhost:8080/about.json>.

## How the stack works

### Containers

```text
 browser ──► web (8081) ─┐
                         ├──► server (8080) ──► db (PostgreSQL, internal only)
 Android app ────────────┘        │
                                  └──► GitHub, Discord, ntfy, Gmail APIs
 phone ──► client_mobile (8082): serves the .apk file only
```

| Service | Built from | What the image does |
| --- | --- | --- |
| `db` | `postgres:19` | Stores accounts, automations, runs and encrypted tokens in the `db_data` volume. Not published on the host. |
| `server` | [`Dockerfile`](Dockerfile) (repository root) | Restores and publishes `server/src/Area.Api` with the .NET 10 SDK, then runs it on the smaller ASP.NET runtime image. |
| `web` | [`src/web-client/Dockerfile`](src/web-client/Dockerfile) | Builds the SvelteKit client with Node.js 24, writing `PUBLIC_API_URL` into it, then serves it with Node on port 8081. |
| `client_mobile` | [`mobile/Dockerfile`](mobile/Dockerfile) | Builds the release `.apk` with a pinned Flutter (3.44.0), then serves the file with nginx. Only with `--profile mobile`. |

### Start order

1. `db` starts; its healthcheck waits until PostgreSQL accepts connections.
2. `server` starts once `db` is healthy. It applies the database migrations from `server/src/Area.Infrastructure/Migrations` **before** it answers its first request: there is nothing to run by hand after a clone. Its healthcheck calls `/health`.
3. `web` starts once `server` is healthy.
4. `client_mobile` does not depend on the server: the server address is typed in the app.

### Inside the server

- **API** (`server/src/Area.Api`): accounts (`/auth/register`, `/auth/login`, `/me`), automations (`/areas`, with on/off, run history and "run now"), service connections (`/connections/...`), catalogue (`/about.json`), health (`/health`) and the OpenAPI document (`/openapi.json`).
- **Connectors** (`server/src/Area.Connectors.*`): each service declares its triggers and reactions in C#. A registry discovers them and generates `/about.json`, so adding a connector does not touch the engine ([HOWTOCONTRIBUTE.md](HOWTOCONTRIBUTE.md#7-adding-a-service-an-action-or-a-reaction) and [server/README.md](server/README.md#add-a-connector)).
- **Engine** (`server/src/Area.Engine`): a scheduler polls each enabled automation's trigger (every minute at most), records each new event once, and queues a run. A worker evaluates the condition, runs the reactions of the `then` or `else` branch, retries temporary failures, and stores every step in the run history.

Detailed design: the [architecture page](documentation/AREA/src/routes/developer/architecture/+page.svelte) and the three decision records ([connectors](documentation/AREA/src/routes/developer/adr-connectors/+page.svelte), [workflow storage](documentation/AREA/src/routes/developer/adr-workflow-storage/+page.svelte), [engine](documentation/AREA/src/routes/developer/adr-engine/+page.svelte)).

## Troubleshooting

| Symptom | Cause and fix |
| --- | --- |
| `required variable TOKEN_ENCRYPTION_KEY is missing a value` | Your `.env` predates this variable (for example after a `git pull`). Add `TOKEN_ENCRYPTION_KEY=$(openssl rand -base64 32)` to `.env`, or copy the line from `.env.example`. |
| `required variable POSTGRES_USER is missing a value: copy .env.example to .env` | No `.env`: run `cp .env.example .env`. |
| `permission denied while trying to connect to the Docker daemon socket` | Linux: add yourself to the `docker` group (Docker post-install steps), then log out and back in. |
| `port is already allocated` / `address already in use` | Another program uses 8080, 8081 or 8082. Find it with `sudo ss -ltnp \| grep 808`, stop it, or change `APK_PORT` for the app download. |
| The web client loads but shows "Unable to reach the API" | `PUBLIC_API_URL` is not the address the browser can reach, or the browser's address is missing from `CORS_ALLOWED_ORIGINS`. Fix `.env`, then `docker compose up --build`. |
| Everyone is logged out after a restart | `JWT_SECRET` is empty: set it (see above). The web client also forgets the session when the page is reloaded. |
| A GitHub trigger fails with "GitHub asked to slow down" | No `GITHUB_TOKEN`: add one and restart. |
| `/health` answers `503` with `"database":"down"` | PostgreSQL is stopped or unreachable: `docker compose ps`, then `docker compose logs db`. |
| The phone cannot open `http://<ip>:8082` | Not on the same network, a firewall blocks the port, or the network isolates devices. Try the phone's own hotspot. |
| The app refuses to install over an existing AREA app | The installed app was signed with another key: uninstall it first. |
| Start again from an empty database | `docker compose down -v && docker compose up --build`. |

Logs of a service: `docker compose logs -f server` (or `db`, `web`, `client_mobile`).

## Develop without Docker

Each part also runs on its own; see its README for the commands:

| Part | Tools | Guide |
| --- | --- | --- |
| Server | .NET SDK 10 (<https://dotnet.microsoft.com/download>) and a PostgreSQL database (the `db` service is enough) | [server/README.md](server/README.md) |
| Web client | Node.js 22 or newer (<https://nodejs.org/>) | [src/web-client/README.md](src/web-client/README.md) |
| Android app | Flutter 3.44.0 (<https://docs.flutter.dev/get-started/install>) and Android Studio or the Android SDK | [mobile/README.md](mobile/README.md) |
| Documentation site | Node.js 22 or newer: `cd documentation/AREA && npm ci && npm run dev` | [documentation/AREA](documentation/AREA) |

`bash start.sh --docker` checks `.env` (it stops with the command to run when `TOKEN_ENCRYPTION_KEY` is missing) and then runs `docker compose up --build`. Without `--docker`, `start.sh` still starts the Plan-milestone prototype from `explorations/`, not the product.

Before opening a pull request, run the same checks as the CI ([.github/workflows/ci.yml](.github/workflows/ci.yml)): `dotnet format`, build and tests for the server; `npm run check`, `npm test` and `npm run build` for the web client; `dart format`, `flutter analyze` and `flutter test` for the app.

## Repository layout

```text
server/                    ASP.NET Core API, engine, connectors and their tests
src/web-client/            SvelteKit web client (JavaScript, French and English)
mobile/                    Flutter Android app, demo script (DEMO.md)
documentation/AREA/        documentation site: architecture, decision records, roadmap, sprints
documentation/security/    evidence notes of the security features
explorations/              Plan-milestone experiments (not the product)
Dockerfile                 server image
docker-compose.yml         the whole stack
.env.example               configuration template
start.sh                   development launcher
HOWTOCONTRIBUTE.md         commit norm, branches, pull requests, adding a connector
```

## Contributing

Read [HOWTOCONTRIBUTE.md](HOWTOCONTRIBUTE.md) before your first commit: the commit message format is checked by a Git hook.

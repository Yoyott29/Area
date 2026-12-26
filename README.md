# AREA

AREA connects services: when an **action** happens in one service (for example a new GitHub issue), AREA runs **reactions** in other services (for example a Discord message and a phone notification), even when nobody is logged in.

Epitech project, team of four. **Status: MVP.** The API (accounts, automations, run history), the engine (scheduler, condition, reactions, retries), the web client and the Android app exist; OAuth2 service connections are in progress. The catalogue has 5 services: Timer, GitHub, Discord, ntfy and Gmail.

- [Documentation](#documentation)
- [Run it locally (developers)](#run-it-locally-developers)
- [Run AREA on a clean machine](#run-area-on-a-clean-machine)
- [Deployment](#deployment)
- [Repository layout](#repository-layout)

## Stack

| Layer | Choice | Why (details in [technical choices](documentation/AREA/src/routes/developer/technical-choices/+page.svelte)) |
| --- | --- | --- |
| Server | ASP.NET Core 10 (C#) | Built-in security and background jobs, already known by the team |
| Database | PostgreSQL 19 | Unique constraints against duplicate runs, `jsonb` for workflows |
| Web client | SvelteKit + Svelte 5 + JavaScript + Paraglide | Shared components, French and English interface |
| Mobile client | Flutter (Android `.apk`) | One codebase, simplest path for a team new to mobile |
| Launch | Docker Compose | One command starts everything |
| Deploy | GitHub Actions, SSH, Docker Compose | A merge on `main` builds the images and restarts the API and the web client on one host, see [Deployment](#deployment) |

## Run it locally (developers)

Nothing about deployment changes how you work. Docker and Git installed, then, from the repository root:

```bash
cp .env.example .env              # once
docker compose up --build         # database + API (8080) + web client (8081); add -d for the background
docker compose down               # stop, keep the data (add -v to also wipe the database)
```

`docker-compose.yml` still builds from your working tree: it is never pointed at a registry, and the files used for deployment (`deploy/`) are not read by it. The sections below start from a machine with nothing on it.

## Run AREA on a clean machine

Everything runs in Docker: you do **not** need .NET, Node.js, Flutter or PostgreSQL on your machine. You need Git, Docker with Docker Compose, and a few small command-line tools. Pick the instructions for your system below, then continue with step 2.

**Machine:** about **10 GB of free disk space** (the Android build image alone takes several GB), 8 GB of RAM or more for the Android build, and an internet connection for the first build. Ports **8080** (API), **8081** (web client) and **8082** (Android app download) must be free.

### 1. Install the prerequisites

#### Ubuntu or Debian

```bash
# Small tools: Git, curl, OpenSSL, Python 3 (used by the mobile demo script)
sudo apt update
sudo apt install -y git curl openssl python3 ca-certificates

# Docker Engine, the Compose plugin and Buildx, with Docker's official install script
curl -fsSL https://get.docker.com -o get-docker.sh
sudo sh get-docker.sh

# Start Docker now and at every boot, and use it without sudo
sudo systemctl enable --now docker
sudo usermod -aG docker "$USER"
```

Log out and log back in (or run `newgrp docker`) so that the new group applies, then go to [Check the installation](#check-the-installation).

The script installs from Docker's own repository. To do it by hand instead, follow <https://docs.docker.com/engine/install/ubuntu/> or <https://docs.docker.com/engine/install/debian/>.

#### Fedora

```bash
sudo dnf install -y git curl openssl python3
curl -fsSL https://get.docker.com -o get-docker.sh
sudo sh get-docker.sh
sudo systemctl enable --now docker
sudo usermod -aG docker "$USER"
```

Log out and log back in, then [check the installation](#check-the-installation). Manual steps: <https://docs.docker.com/engine/install/fedora/>.

#### Arch Linux

```bash
sudo pacman -S --needed git curl openssl python docker docker-compose docker-buildx
sudo systemctl enable --now docker
sudo usermod -aG docker "$USER"
```

Log out and log back in, then [check the installation](#check-the-installation).

#### Windows 10 or 11

AREA runs in Linux containers, so Windows uses WSL 2 (a Linux system inside Windows) and Docker Desktop.

1. Open **PowerShell as administrator** and install WSL 2 with Ubuntu, then restart the computer:

   ```powershell
   wsl --install
   ```

   After the restart, the Ubuntu window opens: choose a Linux user name and password.
2. Install **Docker Desktop**: <https://docs.docker.com/desktop/setup/install/windows-install/>. Keep "Use WSL 2 instead of Hyper-V" checked. Start Docker Desktop, then in **Settings → Resources → WSL integration**, turn on **Ubuntu** and click **Apply & restart**.
3. Open the **Ubuntu** terminal (Start menu) and install the small tools in it:

   ```bash
   sudo apt update
   sudo apt install -y git curl openssl python3
   ```

Run **every command of this README in the Ubuntu terminal**, and keep the repository in the Linux home folder (`~`), not under `/mnt/c/`: builds are much faster there. Docker Desktop must be running whenever you use AREA.

#### macOS

1. Install the Apple command-line tools, which include Git and Python 3 (curl and OpenSSL are already there):

   ```bash
   xcode-select --install
   ```

2. Install **Docker Desktop** for your chip (Apple silicon or Intel): <https://docs.docker.com/desktop/setup/install/mac-install/>, then start it from Applications. Docker Desktop must be running whenever you use AREA.

#### Check the installation

```bash
git --version
docker --version
docker compose version     # must print v2.x
docker run --rm hello-world
```

`hello-world` prints "Hello from Docker!". If it says `permission denied ... docker.sock`, you did not log out and back in after `usermod` (Linux), or Docker Desktop is not started (Windows, macOS).

If the Android build later stops with an out-of-memory error on Docker Desktop, give it more memory in **Settings → Resources**.

### 2. Get the code

The repository is public, so no GitHub account is needed:

```bash
git clone https://github.com/Yoyott29/Area.git
cd Area
```

### 3. Create your `.env`

```bash
cp .env.example .env
```

The values shipped in `.env.example` work as they are on your own machine; its comments explain each variable. Before a demo, fill in `GITHUB_TOKEN` with a token created at <https://github.com/settings/personal-access-tokens/new> (public repositories, read-only, no permission): without it GitHub allows only 60 requests per hour for the whole stack.

A new account must confirm its e-mail before it can log in with a password. The confirmation mail goes to **Mailpit**, a local mail server started with the stack: open <http://localhost:8025> to read it and click the link. To send real mail instead, set the `SMTP_*` variables (for Gmail: `smtp.gmail.com`, port `587`, `SMTP_ENABLE_SSL=true`, your address and an [app password](https://myaccount.google.com/apppasswords)). Accounts that existed before confirmation was added count as confirmed.

Optional: to let each user connect their own GitHub account (the *Connect* button of GitHub on the Services page), register a GitHub OAuth App at <https://github.com/settings/applications/new>. *Homepage URL* is the web client (`http://localhost:8081`); *Authorization callback URL* is the API followed by `/connections/callback` (`http://localhost:8080/connections/callback`). Copy its *Client ID* and a newly generated *Client secret* into `GITHUB_OAUTH_CLIENT_ID` and `GITHUB_OAUTH_CLIENT_SECRET`, and the callback URL into `GITHUB_OAUTH_REDIRECT_URI`, then restart the stack. GitHub shows its consent screen when the user clicks *Connect* and asks for the `public_repo` scope. A user who connected GitHub runs its trigger and reaction on their own account; everyone else, and every user while the three variables are empty, keeps using `GITHUB_TOKEN`. The Services page says which of the two each user's automations use.

`.env` is ignored by Git: never commit it.

### 4. Start the stack

```bash
docker compose up --build                     # database + API (8080) + web client (8081) + Mailpit (8025)
docker compose --profile mobile up --build    # the same, plus the Android app (8082)
```

The first build downloads the base images and takes several minutes; the Android build takes the longest. Later starts reuse the cache. Add `-d` to run in the background.

### 5. Check that it works

```bash
curl localhost:8080/health       # {"status":"healthy","durationMs":4,"dependencies":{"database":{"status":"up","durationMs":3},...}}
curl localhost:8080/about.json   # the services, actions and reactions
```

| URL | What |
| --- | --- |
| <http://localhost:8081> | Web client: create an account, build an automation, follow its runs |
| <http://localhost:8080/openapi.json> | OpenAPI description of the API |
| <http://localhost:8080/about.json> | Catalogue of services, actions and reactions |
| <http://localhost:8080/health> | State of the server and its dependencies (`503` when one is down) |
| <http://localhost:8025> | Mailpit: the mails the server sent (account confirmation links) |
| <http://localhost:8082/client.apk> | Android app (with `--profile mobile`) |

For the guided browser walkthrough, see [src/web-client/DEMO.md](src/web-client/DEMO.md).

### 6. Install the Android app

1. Phone and computer on the **same network**. Some networks and phone hotspots block traffic between devices; the phone's own hotspot works.
2. Find the computer's address on the network: `hostname -I | awk '{print $1}'` on Linux, `ipconfig getifaddr en0` on macOS. On Windows, run `ipconfig` in PowerShell and take the IPv4 address of the Wi-Fi or Ethernet adapter (not the WSL one), and allow Docker Desktop through the firewall if Windows asks.
3. On the phone, open `http://<computer-ip>:8082/client.apk`, download it and allow the installation.
4. In the app, enter the server address `http://<computer-ip>:8080`, then create an account or log in.

### 7. Stop

```bash
docker compose down        # stop and remove the containers, keep the data
docker compose down -v     # also delete the database volume (every account and automation)
```

## Deployment

A merge on `main` is enough: the pipeline builds the images, checks everything it can before touching the host, and restarts the API and the web client on it. The database container is never recreated, so the data survives every deployment.

```text
push on main ──> Images (.github/workflows/images.yml)    build server + web, push main-<sha7> and main
                      │ succeeded
                      ▼
                 Deploy (.github/workflows/deploy.yml)
                      1. pre-flight   deploy/preflight.sh   compose parses · image tags exist · health answers
                      2. ship         deploy/ship.sh        copy docker-compose.yml + deploy/ over SSH
                      3. restart      deploy/deploy.sh      on the host: pull, db untouched, server, then web
                      4. verify       the public health endpoint answers
```

The host needs one unprivileged SSH user that can run Docker, the compose file and a `.env`. It never builds anything and holds no source code.

### Image tags

Both images (`area-server` and `area-web`, built from `src/server` and `src/web-client`, the contexts of `docker-compose.yml`) get two tags, for a push of `main` at commit `1a2b3c4…`:

| Tag | Meaning |
| --- | --- |
| `main-1a2b3c4` | **Immutable.** Branch or tag name, then the short commit SHA. This is what a host runs and what a rollback names. |
| `main` | Moves with the branch. For people; never deployed. |

There is no `latest`. `dev` pushes and `v*` tags are built the same way (`dev-<sha7>`, `v1.4-<sha7>`) but only `main` is deployed. Every image also carries the commit in its labels: `docker inspect --format '{{ index .Config.Labels "org.opencontainers.image.revision" }}' <image>`. The mobile image is not built here: it sits behind the `mobile` profile and is not part of a deployment.

### Where the secrets and settings are configured

Nothing below is in the repository. In GitHub: **Settings → Secrets and variables → Actions** (or the `production` environment, if you want required reviewers on deployments).

| Kind | Name | Used for |
| --- | --- | --- |
| Variable | `IMAGE_PREFIX` | `<registry>/<namespace>` the images are pushed under, registry host first, e.g. `<registry>/<organisation>` |
| Secret | `REGISTRY_USERNAME`, `REGISTRY_PASSWORD` | Push the images, and read them in the pre-flight |
| Variable | `PUBLIC_API_URL` | Optional. API address **as a browser reaches it**, baked into the web image at build time. Unset: `http://localhost:8080`, which only works for a browser on the host itself. |
| Variable | `DEPLOY_HEALTH_URL` | Public URL of the API's `/health`, checked before and after a deployment |
| Secret | `DEPLOY_HOST`, `DEPLOY_USER` | Where to connect, and as which unprivileged user |
| Secret | `DEPLOY_SSH_KEY` | Private key of that user (a key made for this and nothing else) |
| Secret | `DEPLOY_KNOWN_HOSTS` | The host's public key, from `ssh-keyscan -t ed25519 <host>`. Compare its fingerprint with the host's own before saving it: the connection is refused for any other key. |
| Variable | `DEPLOY_DIR` | Optional. Directory on the host, relative to the user's home. Default `area`. |

With `IMAGE_PREFIX` or the registry secrets absent, **Images** still builds both images (a broken Dockerfile still turns the branch red), prints a notice and pushes nothing: the job is green. With any of the settings above absent, **Deploy** prints which ones are needed and does nothing: also green. A repository without a host yet never fails because of this.

`PUBLIC_API_URL` is also asked by the host's `.env` (the server uses it to build its sign-in callback): set the same value in both places. Changing it means running **Images** again (Actions → Images → Run workflow) and deploying the new tag.

### One-time setup of the host

1. Docker with Compose 2.24.4 or later, and a user that is **not** root, has no `sudo`, and is in the `docker` group. Its `~/.ssh/authorized_keys` holds the public half of `DEPLOY_SSH_KEY`.
2. Log in to the registry once as that user, with a **read-only** token: `docker login <registry>`.
3. Create the directory and the `.env`. The `.env` stays on the host: the pipeline never sends or overwrites it.

   ```bash
   mkdir -p ~/area
   # copy .env.example from the repository to ~/area/.env, then replace the demo values:
   # POSTGRES_PASSWORD, JWT_SECRET (openssl rand -base64 48), TOKEN_ENCRYPTION_KEY (openssl rand -base64 32),
   # PUBLIC_API_URL, PUBLIC_WEB_URL and CORS_ALLOWED_ORIGINS for the address people use
   ```

4. The database lives in the volume `<project>_db_data`, and the pipeline runs the stack as the compose project `area` unless `~/area/.env` says otherwise. If a stack already runs on this host from a manual `docker compose up`, the project is the name of the directory it was started from: add `COMPOSE_PROJECT_NAME=<that name>` to `~/area/.env`, or the first deployment starts on an empty database next to the old one. `docker volume ls` shows the existing `…_db_data`.
5. First deployment only: nothing answers on the health URL yet, so start **Deploy** by hand with the box *first_deploy* ticked and a tag that **Images** has pushed (Actions → Deploy → Run workflow). Every later one is automatic.

### Deploy

Merge into `main`. That is all: **Images** then **Deploy** run by themselves, and the run page shows the tag that was deployed. To deploy by hand, start **Deploy** from the Actions tab with a tag, or from a terminal:

```bash
gh workflow run deploy.yml -f tag=main-1a2b3c4
```

### Roll back

Every release stays in the registry under its immutable tag, so going back is a deployment of the previous tag: nothing is rebuilt and the database is not touched. One command, on the host:

```bash
ssh <deploy-user>@<deploy-host> 'cd area && bash deploy/rollback.sh'                    # the release before the current one
ssh <deploy-user>@<deploy-host> 'cd area && bash deploy/rollback.sh main-1a2b3c4'       # a given tag
```

Or without a terminal on the host, the same workflow with the older tag: `gh workflow run deploy.yml -f tag=main-1a2b3c4`. The tags that ran on a host, oldest first, are in `~/area/.deploy-state/history`. `bash deploy/rollback.sh --dry-run` prints what it would run.

A deployment that does not become healthy puts the previous release back by itself and fails the run, so the host is not left half-way; the rollback command is for a release that is healthy but wrong.

Rolling back restarts the code only. A database migration that the newer server applied stays applied: the server applies the migrations of the code it runs at every start, and does not undo them.

### The pre-flight check

`deploy/preflight.sh` runs on the runner before anything is sent. It runs every check, names each one that failed and stops the deployment:

| Check | Fails when |
| --- | --- |
| `compose` | the compose files do not parse together, do not define `db`, `server` and `web`, do not resolve to exactly the two images of this tag, or a service still has a `build:` |
| `tags` | either image of the tag is missing in the registry (never pushed, or no read access) |
| `health` | the health URL of the stack running now does not answer 2xx, so a deployment never starts on top of a host that is already unhealthy |

```bash
bash deploy/preflight.sh --tag main-1a2b3c4 --prefix <registry>/<namespace> --health-url http://localhost:8080/health
```

### What has been exercised, and what is only written

Written and syntax-checked on a machine with no deployment target. **No deployment has run yet**: the first real one is the first time the SSH path, the registry and the host-side script meet.

| Part | Status |
| --- | --- |
| `docker-compose.yml` + `deploy/compose.images.yml` | **Run for real**: `docker compose config` resolves the two images of a tag, no `build:` left, `db` unchanged |
| `deploy/preflight.sh` | **Run for real**: `compose` passes, `health` passes and fails as expected against a local stack, `tags` fails with the right message against a registry that does not exist. A `tags` check that *passes* has not been seen. |
| `deploy/images.sh`, `deploy/deploy.sh`, `deploy/ship.sh`, `deploy/rollback.sh` | **Dry run only**: the commands they print are the commands they run, but none of them has touched Docker or SSH. `deploy/rollback.sh` picks its target from a history file, tested with a made-up one. |
| `images.yml`, `deploy.yml` | **Not run.** YAML syntax checked, `shellcheck` clean on the scripts; GitHub has never executed them. |
| Registry push, SSH, the host's `.env`, the health wait, the automatic rollback after an unhealthy start | **Not exercised**: they need the host. |

Not covered by design: the pipeline does not check that CI is green on the commit it deploys. Protect `main` so that only pull requests with a green CI reach it.

## Repository layout

```text
src/server/                ASP.NET Core API, engine, connectors, their tests and the server Dockerfile
src/web-client/            SvelteKit web client (JavaScript, French and English)
src/mobile/                Flutter Android app: README.md (develop, build), DEMO.md (demo script), DOC.md (progress)
documentation/AREA/        documentation site (cd documentation/AREA && npm ci && npm run dev, needs Node.js 22+)
documentation/security/    evidence notes of the security features
explorations/              Plan-milestone experiments (not the product)
docker-compose.yml         the whole stack
deploy/                    deployment: image build, pre-flight, host script, rollback, compose override for built images
.github/workflows/         ci.yml (checks), images.yml (build + push), deploy.yml (deployment), and the repository automations
.env.example               configuration template
HOWTOCONTRIBUTE.md         commit norm, branches, pull requests, adding a connector
```

## Documentation

The whole documentation site lives at **[area-documentation.vercel.app](https://area-documentation.vercel.app/)**: the user guide (what AREA does, the catalogue, how to build an automation) and the developer notes (architecture, engine internals, database schema, token encryption and the technical choices behind them). Its sources are in `documentation/AREA/`: `npm ci && npm run dev` in that folder serves it locally, and it is deployed from `main`.

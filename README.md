# AREA

AREA connects services: when an **action** happens in one service (for example a new GitHub issue), AREA runs **reactions** in other services (for example a Discord message and a phone notification), even when nobody is logged in.

Epitech project, team of four. **Status: MVP.** The API (accounts, automations, run history), the engine (scheduler, condition, reactions, retries), the web client and the Android app exist; OAuth2 service connections are in progress. The catalogue has 5 services: Timer, GitHub, Discord, ntfy and Gmail.

- [Documentation](#documentation)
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

## Repository layout

```text
src/server/                ASP.NET Core API, engine, connectors, their tests and the server Dockerfile
src/web-client/            SvelteKit web client (JavaScript, French and English)
src/mobile/                Flutter Android app: README.md (develop, build), DEMO.md (demo script), DOC.md (progress)
documentation/AREA/        documentation site (cd documentation/AREA && npm ci && npm run dev, needs Node.js 22+)
documentation/security/    evidence notes of the security features
explorations/              Plan-milestone experiments (not the product)
docker-compose.yml         the whole stack
.env.example               configuration template
HOWTOCONTRIBUTE.md         commit norm, branches, pull requests, adding a connector
```

## Documentation

The whole documentation site lives at **[area-documentation.vercel.app](https://area-documentation.vercel.app/)**: the user guide (what AREA does, the catalogue, how to build an automation) and the developer notes (architecture, engine internals, database schema, token encryption and the technical choices behind them). Its sources are in `documentation/AREA/`: `npm ci && npm run dev` in that folder serves it locally, and it is deployed from `main`.

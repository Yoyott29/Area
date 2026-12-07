# Exploration: Docker + client + server

Minimal demo grouping our 4 technical choices: **ASP.NET Core 10** (server), **PostgreSQL** (db), **Svelte 5** (web client), **Flutter** (mobile client), all started with Docker. Each client has ONE button that inserts a click in the database and shows the count.

```
explorations/
  api/      ASP.NET Core minimal API + EF Core (Npgsql), Dockerfile
  db/       notes + schema.sql (proposed full AREA schema; the demo itself uses EF Core EnsureCreated)
  area-format/  workflow JSON examples, JSON Schema and about.json of the real project
  web/      Svelte 5 + Vite app, Dockerfile (build + nginx on 8081)
  mobile/   Flutter app (android/ is generated at build time), Dockerfile builds the APK
  docker-compose.yml
  .env.example
```

## Run with Docker

```bash
cd explorations
cp .env.example .env            # credentials (git-ignored)
docker compose up --build       # db + server + client_web
```

- Web client: http://localhost:8081 (button "Ping server / +1 click" on the home page)
- API: http://localhost:8080 — `/health`, `/api/clicks` (GET, POST), `/about.json`, `/openapi/v1.json`
- Stop: `docker compose down` (add `-v` only to also wipe the database)

Mobile APK (big Flutter image, first build is slow, so it is a compose profile):

```bash
docker compose --profile mobile up --build   # builds client.apk into the shared volume
# then download http://localhost:8081/client.apk
```

If the browser is not on the same machine as Docker, set `PUBLIC_API_URL=http://<host-ip>:8080` in `.env` (the web client calls the API from the browser).

## Run each part without Docker

```bash
# db
docker run --rm -p 5432:5432 -e POSTGRES_USER=area -e POSTGRES_PASSWORD=area -e POSTGRES_DB=area postgres:19
# api (default connection string matches the line above; override with ConnectionStrings__Database)
cd api && dotnet run                  # http://localhost:8080
# web
cd web && npm install && npm run dev  # http://localhost:5173 (API url: VITE_API_URL, default http://localhost:8080)
# mobile (needs the Flutter SDK; run `flutter create --platforms android .` once)
cd mobile && flutter run              # server URL is a text field, default http://10.0.2.2:8080 (emulator)
```
On a real phone use `http://<LAN IP of the PC>:8080` in the text field.
The root `start.sh` starts api + web dev server (`bash start.sh`), or the whole stack with `bash start.sh --docker`.

## Demo script (defense)

1. `docker compose up --build` — show the 3 containers (`docker compose ps`), db is `healthy`.
2. `curl localhost:8080/health` then `curl localhost:8080/about.json` — server up and talking to the db.
3. Open http://localhost:8081, click the button: the count goes up (web -> API -> PostgreSQL).
4. Mobile: install `client.apk` from http://localhost:8081/client.apk (or run the app), click: the count continues from the web one (same database).
5. `docker compose down && docker compose up` — count is kept (named volume).

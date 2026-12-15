# Benchmarks

Scripts behind the "measured locally" numbers in [technical choices](../../documentation/AREA/src/routes/developer/technical-choices/+page.svelte). Measured on 2026-12-01 (i7-11800H laptop, Node 22, .NET 10, Go 1.25, PostgreSQL 17 in Docker).

| Folder | What it measures | Used in | Run |
| --- | --- | --- | --- |
| `front/` | Build time and gzip bundle size of default Vite templates (Svelte, React, Vue, vanilla) | [frontend](../../documentation/AREA/src/routes/developer/frontend/+page.svelte) | `bash front/run.sh` |
| `back/` | Startup time and memory of a hello-world server (ASP.NET Core, Fastify, Go) | [backend](../../documentation/AREA/src/routes/developer/backend/+page.svelte) | `bash back/run.sh` |
| `db/` | 8 processes inserting the same 5,000 events: duplicates and errors (PostgreSQL vs SQLite) | [persistence](../../documentation/AREA/src/routes/developer/persistence/+page.svelte) | `docker run -d --rm -p 55432:5432 -e POSTGRES_PASSWORD=bench postgres:17`, then `cd db && npm install && node run.mjs` |

`out.txt` files are the raw results we got. Numbers depend on the machine: compare options against each other, not with other machines.

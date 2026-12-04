# Persistence

**Decision: PostgreSQL 18.** Runner-up: SQLite. Last reviewed: 2026-12-01.

## 1. Scope: what the database must do in AREA

The database is the memory of a product that runs on its own. It stores:

- **users** and their **linked external identities** (OIDC), with password hashes;
- **service connections** with OAuth2 access and refresh tokens, **encrypted** (SEC-CRYPTO);
- **workflows**: an ordered list of nodes, each with its own parameters (a Gmail filter, a Discord channel, a condition...);
- **executions** and their steps, so users can see what happened and failed runs can be replayed (ENG-RETRY);
- **seen events** per hook, so the same mail or issue never triggers a workflow twice (subject: "Hooks").

The API, the hook runner and the engine write at the same time. Everything runs in Docker Compose and must survive a restart.

## 2. Criteria

C1 to C5 come from the first version of this document. C6 to C9 were added after review.

| # | Criterion | Weight | Why it matters for us |
| --- | --- | --- | --- |
| C1 | Integrity and transactions | 20 % | A run, its steps and the "event seen" mark must be written together or not at all. |
| C2 | Deduplication | 15 % | The subject requires that the same occurrence is not treated as new forever. |
| C3 | Flexible configuration | 10 % | Each node type has different parameters; we add node types often (ENG-EXT). |
| C4 | Concurrent writers | 15 % | Hooks, engine and API write at the same moment. |
| C5 | Operations | 5 % | One more container to run, back up and restore. |
| C6 | **Maintainability / handover** | 10 % | A newcomer must understand the data model: explicit schema, migrations, standard SQL. |
| C7 | **Libraries for our tasks** | 10 % | .NET driver, ORM with migrations, job storage, test containers. |
| C8 | **Alive / support policy** | 5 % | Security fixes for the whole project and after. Low weight: all three are very active. |
| C9 | **Team factor** | 10 % | Everyone has already used a SQL database. See section 9. |

**How weights were chosen:** correctness comes first (C1, C2, C4 = 50 %), because a lost or duplicated event is a visible bug in an automation product. Operations and support get 5 % each because all options are easy to run in Docker and all are maintained.

## 3. Options considered

- **PostgreSQL.** Client/server relational database. Transactions, foreign keys, unique constraints, `INSERT ... ON CONFLICT`, and `jsonb` columns that can be indexed and queried.
- **SQLite.** Embedded database in a single file, no server. Full SQL and transactions, JSON functions, but **one writer at a time** per database file.
- **MongoDB.** Document database. Flexible documents, unique indexes. Multi-document transactions need a replica set.

Not kept: MySQL/MariaDB (would work, but PostgreSQL has better JSON support and the same operational cost), Redis as the main store (no relational integrity, data in memory).

## 4. Comparison

Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.

| Option | C1 Integrity (20) | C2 Dedup (15) | C3 Flexible (10) | C4 Concurrency (15) | C5 Ops (5) | C6 Handover (10) | C7 Libraries (10) | C8 Alive (5) | C9 Team (10) | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **PostgreSQL** | 5: transactions, foreign keys, checks | 5: unique constraint + `ON CONFLICT DO NOTHING` (measured, 5.1) | 5: `jsonb`, indexable | **5**: many writers, row locks, `SKIP LOCKED` | 4: one container, `pg_dump` | 5: explicit schema, standard SQL, EF migrations | 5: Npgsql, EF Core, Quartz/Hangfire storage | 5: 5-year support per major | **5**: everyone knows SQL | **4.95** |
| SQLite | 5: transactions, foreign keys | 5: same unique constraint | 3: JSON functions, no `jsonb`-style index | **2**: one writer at a time; without a busy timeout about 80 % of writes failed (5.1) | 5: a file, no server | 4: SQL, but limited `ALTER TABLE` | 4: EF Core provider; job stores less used | 5: supported to 2050 | 4: SQL known | 4.05 |
| MongoDB | 3: multi-document transactions need a replica set | 4: unique index | **5**: native documents | 4: good | 3: replica set config, SSPL licence | 3: schema is implicit in code; relations rebuilt by hand | 3: good driver; EF Core provider without migrations | 5: 9.0 released 2026-09 | 2: no one has used it | 3.50 |

**Reading the result.** PostgreSQL is the only option with no weak point. SQLite is a serious second choice for a single-process app, but our hook runner and API write concurrently. MongoDB's flexibility is real, but `jsonb` gives us the same flexibility for node parameters while keeping relations (user → connections → workflows → executions) safe. Without the team factor, the order stays the same (4.94 / 4.06 / 3.67).

## 5. Benchmarks

### 5.1 Measured by us: concurrent writers and deduplication

This test reproduces the hook problem: several workers see the same events and try to record them.

Machine: Intel i7-11800H, 15 GB RAM, Debian 13, Node 22.23.4, 2026-12-01.
Setup: table `seen_events(hook_id, external_id, payload, ...)` with `UNIQUE(hook_id, external_id)`. **8 separate processes** each insert the **same 5,000 event ids** (40,000 attempts, 5,000 unique), one transaction per insert, with `INSERT ... ON CONFLICT DO NOTHING`. Run twice.

- PostgreSQL 17.11 (`postgres:17-alpine` container), driver `pg` 8.
- SQLite 3.53.4 (Node's built-in `node:sqlite`), WAL mode, file on tmpfs.

| Database | Setting | Rows stored (expected 5,000) | Duplicates skipped | Errors | Result |
| --- | --- | --- | --- | --- | --- |
| **PostgreSQL 17** | default | **5,000 / 5,000** (both runs) | 35,000 | **0** | Correct |
| SQLite (WAL) | `busy_timeout = 0` (default) | 4,218 and 3,969 | 4,400 and 3,404 | **31,382 and 32,627** `SQLITE_BUSY` | **Events lost** unless the app retries |
| SQLite (WAL) | `busy_timeout = 5000 ms` | 5,000 / 5,000 | 35,000 | 0 | Correct: writers wait in line |

What we learn:

- A **unique constraint** gives exact deduplication in both databases, even with 8 concurrent writers. This is the mechanism we will use for hooks.
- SQLite accepts only one writer at a time. With default settings, about 80 % of concurrent writes failed. A busy timeout fixes it by making writers queue, which is fine at small scale but is one more setting that, if forgotten, silently loses events.
- Speed is **not** comparable here: the SQLite file was in memory (tmpfs, no disk sync), while each PostgreSQL insert was a network round trip plus a disk sync through Docker (about 60 s for 40,000 single-row transactions). We do not draw a speed conclusion from it.

### 5.2 Cited: what each vendor documents about concurrency

- SQLite, "Appropriate Uses For SQLite": "SQLite supports an unlimited number of simultaneous readers, but it will only allow one writer at any instant in time." And: "If many threads and/or processes need to write the database at the same instant (and they cannot queue up and take turns) then it is best to select a database engine that supports that capability, which always means a client/server database engine."
- MongoDB, "Production Considerations (Transactions)": standalone deployments "do not support transactions. To use transactions, your deployment must be a multiple node replica set." By default a transaction must run in less than one minute.

We looked for a recent, independent and reproducible benchmark of PostgreSQL `jsonb` against MongoDB. The ones we found are old (2019–2020) or sponsored by a vendor, so we do not use them. At our scale (thousands of rows, not millions), raw speed does not decide.

### 5.3 Measured by us: our exploration

`explorations/` (server+web+db+mobile demo, runs with `docker compose up --build`) runs PostgreSQL in Docker Compose with the ASP.NET Core API (`explorations/api`, `explorations/db`). The API connects through EF Core + Npgsql, creates its table at startup, and `/health` reports whether the database is reachable. In the real project, `EnsureCreated()` is replaced by EF Core migrations.

### 5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)

| Database | Used by | Admired |
| --- | --- | --- |
| PostgreSQL | **57.9 %** | **62.3 %** |
| SQLite | 42.1 % | 56.4 % |
| MySQL | 35.1 % | 38.2 % |
| MongoDB | 19.0 % | 38.5 % |

PostgreSQL is both the most used and the most admired database in the survey, which helps handover: most developers who join can read and change it.

## 6. Libraries we will use for our tasks

Versions checked on NuGet / Docker Hub on 2026-12-01. We use the 10.0.x line of the .NET packages to match .NET 10 ([backend.md](backend.md)).

| Our task | Package / tool | Latest / date | Note |
| --- | --- | --- | --- |
| Driver | `Npgsql` | 11.0.0 / 2026-11-20 (1.16 B downloads) | Official .NET driver, async, supports `jsonb` and arrays |
| ORM and migrations | `Npgsql.EntityFrameworkCore.PostgreSQL` | 11.0.0 / 2026-11-20 (582 M) | `dotnet ef migrations add` / `database update`; maps C# types to `jsonb` |
| Hand-written SQL | `Dapper` | 2.1.100 / 2026-11-20 (850 M) | For `INSERT ... ON CONFLICT` and `FOR UPDATE SKIP LOCKED` queries |
| Job storage | `Quartz` (ADO store) or `Hangfire.PostgreSql` | 4.9.0 / 2026-11-30; 1.21.1 / 2026-02-11 | Scheduler state survives restarts, no Redis needed |
| Tests with a real database | `Testcontainers.PostgreSql` | 4.17.0 / 2026-11-16 (66 M) | Starts a throw-away PostgreSQL per test run |
| Backup and restore | `pg_dump` / `pg_restore` | ship with PostgreSQL | Scripted in Compose, documented in `README.md` |
| Health check | `NpgsqlConnection` open + `SELECT 1` | built in | Used by `/health` (SYS-HEALTH) |

Key PostgreSQL features we rely on: `UNIQUE` constraints and `ON CONFLICT DO NOTHING` (dedup), `jsonb` with GIN indexes (node parameters), `FOR UPDATE SKIP LOCKED` (several workers take jobs without collision), foreign keys with `ON DELETE CASCADE` (deleting a user removes their connections and workflows), and per-role grants (the app user cannot drop tables).

## 7. Maintenance and handover

- **The schema is the documentation.** Tables, foreign keys and constraints show the model; a newcomer can read it with any SQL client. In MongoDB this knowledge would live only in the C# code.
- **Migrations are code.** Each change is an EF Core migration file in Git, reviewed in a PR, applied automatically at startup or by a command.
- **Standard SQL.** Everything we use is in the PostgreSQL docs; no proprietary query language.
- **Persistence model doc.** A first proposal (tables, diagram, dedup rule, tested SQL) is in [architecture/database.md](../architecture/database.md); task S9 finalises it as the subject requires.
- **Operations.** One official Docker image, one volume, one `pg_dump` command for backups.

## 8. Ecosystem health

| | PostgreSQL | SQLite | MongoDB |
| --- | --- | --- | --- |
| Latest | 19.0 (2026-11-19); 18.7 current minor of 18 | 3.54.1 (2026-10-16); patches to older branches 2026-11-13 | 9.0 (September 2026) |
| Version we would use | **18** (first release 2025-09-25, supported to **2030-11-14**) | n/a | n/a |
| Support policy | 5 years per major; minor releases at least every 3 months | Long-term support announced to 2050 | 9.0 supported to 2031-10-31 |
| Licence | PostgreSQL licence (permissive) | Public domain | SSPL (server), not OSI-approved |
| Activity (GitHub mirror) | postgres/postgres: 23 k stars, commits daily | sqlite/sqlite: 11.2 k stars, commits daily | mongodb/mongo: 28.8 k stars, commits daily |

Why 18 and not 19: 19.0 is 12 days old; we take the previous major, which has 7 minor releases of fixes and is supported for four more years. Moving to 19 later is a `pg_upgrade` or a dump and restore.

## 9. Team factor

- **Every team member has already used a SQL database.** Writing a query, reading a schema or debugging a constraint error needs no training. PostgreSQL is the most common SQL server today (57.9 % of respondents in the SO 2026 survey).
- The server owner's .NET background matches the PostgreSQL + EF Core + Npgsql combination, which is a standard pairing with good documentation.
- No one has used MongoDB. Its modelling (embedding vs referencing, no joins by default) is a new way of thinking we would learn during the MVP, on the part where bugs lose data.

## 10. Decision

**PostgreSQL 18.** Unique constraints give exact deduplication of hook events, even with concurrent writers (measured). `jsonb` stores node parameters flexibly without giving up foreign keys between users, connections, workflows and executions. Concurrent writers are handled by the database, not by retry settings in our code. Everyone in the team knows SQL, and it is the most used and most admired database in the latest survey.

**Fallback: SQLite** (with WAL and a busy timeout) only if we had to drop the database container, for example for a very small demo. It keeps the same SQL and EF Core code.

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| One more container to run and back up | Official image, named volume, `pg_dump` script and restore test documented in `README.md` |
| OAuth tokens leak through a database dump | Tokens encrypted with AES-GCM before storage, key outside the database and the repo (SEC-CRYPTO); app user with minimal grants |
| `jsonb` becomes a dumping ground with no structure | Each node type declares its parameter schema (ENG-EXT); validated when the workflow is saved |
| Migration conflicts between branches | One migration owner; migrations reviewed like code |
| Hooks and engine compete for the same rows | `FOR UPDATE SKIP LOCKED` for job pickup, unique constraint for events |
| Database not ready when the API starts | Compose health check on PostgreSQL + retry at startup (already in the exploration) |

## 12. Sources

- PostgreSQL versioning policy and supported versions: https://www.postgresql.org/support/versioning/
- PostgreSQL JSON types: https://www.postgresql.org/docs/current/datatype-json.html
- PostgreSQL `INSERT ... ON CONFLICT`: https://www.postgresql.org/docs/current/sql-insert.html
- SQLite, Appropriate Uses: https://www.sqlite.org/whentouse.html
- SQLite release history: https://sqlite.org/chronology.html ; long-term support: https://sqlite.org/lts.html
- MongoDB transactions in production: https://www.mongodb.com/docs/manual/core/transactions-production-consideration/
- MongoDB lifecycle dates: https://www.mongodb.com/legal/support-policy/lifecycles
- MongoDB SSPL: https://www.mongodb.com/legal/licensing/server-side-public-license
- Npgsql EF Core JSON mapping: https://www.npgsql.org/efcore/mapping/json.html
- Stack Overflow Developer Survey 2026: https://survey.stackoverflow.co/2026/technology/data
- NuGet packages: https://www.nuget.org/packages/Npgsql, https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL, https://www.nuget.org/packages/Testcontainers.PostgreSql
- GitHub mirrors: https://github.com/postgres/postgres, https://github.com/sqlite/sqlite, https://github.com/mongodb/mongo

# Back-end (application server)

**Decision: C# / ASP.NET Core 10 (LTS), minimal APIs.** Runner-up: Go. Fallback: TypeScript / Fastify. Last reviewed: 2026-12-01.

## 1. Scope: what the server must do in AREA

All business logic lives in the server (subject: "Clients & Server"). Concretely it must:

- serve an **HTTP API described by OpenAPI**, plus a browsable interface, and fail a test when code and description disagree;
- handle **local accounts** (register, confirm, log in) and **OpenID Connect** login;
- store **OAuth2 delegated tokens** for services (GitHub, Gmail, Google Drive, Google Calendar) and refresh them, encrypted at rest (SEC-CRYPTO);
- run **hooks with nobody logged in**: timers, polling and webhooks, without triggering the same event twice;
- run the **workflow engine**: a linear chain of nodes, one optional condition with two branches, at least 4 reactions, data substitution like `{{ trigger.subject }}` that never runs user code; retries without duplicate effects (ENG-RETRY);
- let us **add a connector without touching the engine** (ENG-EXT) and expose the catalogue in `about.json`;
- expose `/health` with the state of each dependency (SYS-HEALTH);
- run in Docker Compose next to PostgreSQL ([persistence.md](persistence.md)).

## 2. Criteria

C1 to C5 come from the first version of this document. C6 to C8 were added after review (the old "team experience" criterion becomes the fuller C8). C9 is kept low on purpose.

| # | Criterion | Weight | Why it matters for us |
| --- | --- | --- | --- |
| C1 | OpenAPI contract | 15 % | Clients and server are built in parallel; the OpenAPI file is the contract and must be tested in CI. |
| C2 | Security | 15 % | Passwords, OIDC, OAuth2 tokens of real accounts, rate limiting, encryption at rest. |
| C3 | Background work | 15 % | Hooks and the engine must run with no client connected, with retries and no duplicates. |
| C4 | Testability | 5 % | Tests on every PR. Low weight: all three options are good here. |
| C5 | **Maintainability / handover** | 15 % | Typing, conventions imposed by the framework, readability, docs, hiring pool. |
| C6 | **Libraries for our tasks** | 10 % | OAuth2/OIDC, scheduling, ORM and migrations, HTTP resilience, i18n of errors. |
| C7 | **Alive / support policy** | 10 % | We need security patches during and after the project. |
| C8 | **Team factor** | 10 % | The server is the critical path of the roadmap. See section 9. |
| C9 | Performance | 5 % | A few users and hooks polling every few minutes: all options are far above our needs. |

**How weights were chosen:** the three hard requirements of the subject that are specific to the server (contract, security, background work) get 15 % each, as does handover. Performance gets 5 % because the benchmarks below show every option handles tens of thousands of requests per second, and we need a few per second.

## 3. Options considered

- **C# / ASP.NET Core 10, minimal APIs.** Microsoft's open-source web framework. OpenAPI generation, authentication (cookies, JWT, OIDC), rate limiting, data protection and background services are part of the platform. Minimal APIs keep endpoints short, without MVC controllers or server-rendered pages.
- **TypeScript / Node.js + Fastify 5.** Fast Node framework with JSON-schema validation and an official OpenAPI plugin. Same language as the web client. Security, jobs and ORM are separate packages to choose and maintain.
- **Go (standard `net/http` + chi).** Small language, fast static binaries, strong standard library for HTTP and crypto. OpenAPI is usually contract-first (generate code from the YAML). Fewer "batteries" for auth and jobs.

Not kept: Java/Kotlin Spring Boot (capable, but nobody in the team uses it and it is heavier to start), Python FastAPI (good OpenAPI, weaker typing at scale and no team experience), NestJS (Node with more structure, same trade-offs as Fastify plus more abstraction).

## 4. Comparison

Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.

| Option | C1 OpenAPI (15) | C2 Security (15) | C3 Background (15) | C4 Tests (5) | C5 Handover (15) | C6 Libraries (10) | C7 Alive (10) | C8 Team (10) | C9 Perf (5) | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **ASP.NET Core 10** | 4: built-in generator, build-time file for CI; UI needs a package (Scalar) | **5**: Identity, OIDC, JWT, rate limiter, Data Protection, `AesGcm` built in | **5**: `BackgroundService` built in; Quartz/Hangfire store jobs in PostgreSQL | 5: `WebApplicationFactory`, Testcontainers | 4: strong typing and conventions; DI and middleware need explaining | **5**: first-party packages for most tasks | **5**: LTS until 2028-11-14 | **5**: server owner knows C# | 5 | **4.70** |
| TypeScript / Fastify | 4: `@fastify/swagger` from JSON schemas | 3: rate limit, OIDC (`openid-client`), crypto are separate packages to assemble | 3: BullMQ needs Redis; `pg-boss` uses PostgreSQL but is a third-party choice | 4: Vitest, `inject()` | 3: TypeScript strictness is optional; no imposed structure; npm churn | 4: huge npm, uneven quality | 5: Node 24/26 LTS, Fastify active | 3: web owner knows TypeScript, server owner does not | 4 | 3.55 |
| Go | 3: contract-first with `oapi-codegen` works; code-first is weak | 4: excellent crypto stdlib; OIDC via `go-oidc`, `x/oauth2` | 4: goroutines and tickers; `river` queue on PostgreSQL | 5: built-in test tool, fast | 4: small language, `gofmt`; few framework conventions, verbose errors | 3: fewer ready-made pieces (no Identity equivalent) | 5: two releases a year | 1: no one has used Go | 5 | 3.65 |

**Reading the result.** ASP.NET Core leads on security and background work, which are the riskiest parts of AREA, and on the team factor. Without the team factor it still leads (4.67 vs 3.94 for Go and 3.61 for Fastify), so the choice does not rest only on familiarity. Go would be the best pick for raw efficiency (startup, memory), which we do not need.

## 5. Benchmarks

### 5.1 Cited: TechEmpower Framework Benchmarks, Round 23

Round 23 is the **last** round: the TechEmpower/FrameworkBenchmarks repository was archived on 2026-03-24 (status checked on GitHub). Round 23 data comes from the run of 2025-01-30 on TechEmpower's "Citrine" hardware. We read the numbers from the official results file (`round23/ph.json`). Values are the best requests per second over the tested concurrency levels; rank is among all implementations of that test.

| Implementation (TFB name) | JSON serialization: req/s (rank) | Fortunes (DB query + HTML): req/s (rank) |
| --- | --- | --- |
| ASP.NET Core, low-level platform (`aspnetcore`) | 2,546,481 (#55 / 540) | 741,878 (#34 / 518) |
| **ASP.NET Core, minimal APIs (`aspnetcore-minimal`)**, our style | **2,051,573 (#105)** | **609,967 (#53)** |
| Fastify (`fastify`, `fastify-postgres`) | 844,960 (#229) | 265,827 (#164) |
| Go standard library (`go`, `go-pgx`) | 388,485 (#336) | 155,510 (#236) |
| Go + Gin (`gin`) | 498,192 (#311) | 110,596 (#286) |
| Go + chi (`chi`) | 352,272 (#343) | 113,624 (#282) |

Limits: TFB code is tuned by each framework's community, the DB drivers differ (`fastify-postgres` vs `go-pgx`), and some Go entries not shown (fasthttp-based) score much higher. The point for us: ASP.NET Core minimal APIs are among the fastest mainstream stacks, so performance is never a reason to leave it.

### 5.2 Measured by us: hello-world server, startup and memory

Machine: Intel i7-11800H (16 threads), 15 GB RAM, Debian 13, 2026-12-01.
Servers: one `GET /json` endpoint returning `{"message":"Hello, World!"}`, logging off.
- ASP.NET Core: `WebApplication.CreateSlimBuilder`, .NET SDK 10.0.404, `dotnet publish -c Release`, run with `dotnet Hello.dll`.
- Fastify 5.12.8 on Node 22.23.4, one process (no cluster).
- Go 1.25.14 `net/http`, static binary built in the `golang:1.25-alpine` image and run on the host.
Method: start time = from process launch to first `200 OK` (polling every 5 ms), 3 runs. Memory = resident set size (RSS) 1 s after start, and after load. Load = `autocannon -c 100 -d 10` after a 5 s warm-up.

| Server | Startup to first response (3 runs) | RSS idle | RSS after load | Throughput (req/s) | Latency p50 / p99 |
| --- | --- | --- | --- | --- | --- |
| **ASP.NET Core 10** | 145 – 148 ms | 69 MB | 85 MB | 82,451 | 1 ms / 2 ms |
| Fastify 5 (Node 22) | 108 – 121 ms | 75 MB | 104 MB | 68,474 | 1 ms / 2 ms |
| Go 1.25 | 6 – 37 ms | 5 MB | 15 MB | 85,958 | 1 ms / 2 ms |

Honest reading:

- **Throughput is limited by the load tool, not by the servers.** `autocannon` is a single Node process on the same machine; ASP.NET Core and Go both hit the same ceiling (~82–86 k req/s). Use 5.1 for a real throughput comparison.
- Go is clearly lighter: 14x less memory at idle and near-instant start. ASP.NET Core and Node are similar (~70 MB idle, ~150 ms start).
- For AREA these are all fine: one server container, startup under a second, memory well under 200 MB.

### 5.3 Measured by us: our exploration

`explorations/api` (server+web+db+mobile demo in `explorations/`) is an ASP.NET Core 10 minimal API with EF Core + Npgsql. It serves `/openapi/v1.json` generated by `Microsoft.AspNetCore.OpenApi`, a `/health` endpoint that checks the database, and an `about.json` skeleton. It shows the OpenAPI generation and the PostgreSQL connection work with very little code.

### 5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)

| Technology | Used by | Admired |
| --- | --- | --- |
| ASP.NET Core | 19.9 % | **58.0 %** |
| Node.js | **46.4 %** | 46.1 % |
| Fastify | 3.5 % | 42.8 % |
| C# (language) | 27.1 % | 50.0 % |
| TypeScript (language) | 43.8 % | 53.0 % |
| Go (language) | 16.5 % | 49.5 % |

ASP.NET Core is the most admired of the three server options. Node/TypeScript has more users, which favours handover; C# is still used by more than a quarter of developers.

## 6. Libraries we will use for our tasks

Versions and dates checked on NuGet on 2026-12-01. Microsoft packages are released together with each .NET version: we use the **10.0.x** line (latest 10.0.15 runtime, 2026-11-10); 11.0.0 shown below is the newest line, published the same day as .NET 11. Downloads are all-time NuGet totals.

| Our task | Package | Latest / date | Downloads | Note |
| --- | --- | --- | --- | --- |
| OpenAPI document | `Microsoft.AspNetCore.OpenApi` | 11.0.0 / 2026-11-10 | 308 M | First-party, `AddOpenApi()` + `MapOpenApi()` |
| OpenAPI file at build time (contract test) | `Microsoft.Extensions.ApiDescription.Server` | 10.0.x | n/a | Writes `openapi.json` on build; CI fails if it differs from the committed file |
| Browsable API UI | `Scalar.AspNetCore` | 3.4.0 / 2026-11-30 | 67.9 M | Alternative: `Swashbuckle.AspNetCore` 11.0.1 (UI only) |
| Contract and integration tests | `Microsoft.AspNetCore.Mvc.Testing`, `xunit.v3`, `Testcontainers.PostgreSql` | 11.0.0 / 4.0.3 / 4.17.0 | 474 M / 77 M / 66 M | Real PostgreSQL in tests |
| Local accounts (password hashing, email confirmation, lockout) | `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | 11.0.0 / 2026-11-10 | 319 M | PBKDF2 hashing, confirmation tokens built in |
| OIDC login | `Microsoft.AspNetCore.Authentication.OpenIdConnect`, `...JwtBearer` | 11.0.0 / 2026-11-10 | 708 M | First-party. `OpenIddict.AspNetCore` 7.10.0 if we issue our own tokens to the mobile app |
| OAuth2 for GitHub login | `AspNet.Security.OAuth.GitHub` | 11.0.0 / 2026-11-10 | 3.5 M | aspnet-contrib project |
| Gmail / Google APIs | `Google.Apis.Gmail.v1` | 1.78.0 / 2026-11-12 | 24.8 M | Official Google client. GitHub calls go through a typed `HttpClient` (`Octokit` 14.0.0 was last released 2025-01-08) |
| Retries and timeouts on outgoing calls | `Microsoft.Extensions.Http.Resilience` | 11.0.1 / 2026-11-21 | 213 M | Polly 8 inside; helps ENG-RETRY |
| Scheduling hooks | `BackgroundService` (built in), `Quartz` | Quartz 4.9.0 / 2026-11-30 | 203 M | Quartz stores jobs in PostgreSQL. Alternative: `Hangfire.Core` 1.8.25 + `Hangfire.PostgreSql` 1.21.1 |
| ORM and migrations | `Microsoft.EntityFrameworkCore` + `Npgsql.EntityFrameworkCore.PostgreSQL` | 11.0.0 / 2026-11-20 | 2.8 B / 582 M | `dotnet ef migrations`; `jsonb` mapping |
| Hand-written SQL where needed | `Dapper` | 2.1.100 / 2026-11-20 | 850 M | For dedup queries with `ON CONFLICT` if EF is awkward |
| Input validation | built-in minimal API validation, or `FluentValidation` | 12.2.0 / 2026-10-10 | 1.2 B | Validation errors as `ProblemDetails` |
| Encryption at rest (SEC-CRYPTO) | `System.Security.Cryptography.AesGcm`, ASP.NET Core Data Protection | built in | n/a | Key outside the database and the repo |
| Rate limiting (SEC-AUTH) | `Microsoft.AspNetCore.RateLimiting` | built in | n/a | Per-IP and per-user limits on login |
| Health checks (SYS-HEALTH) | `AddHealthChecks()` / `MapHealthChecks()` | built in | n/a | One check per dependency |
| Translated API errors | `Microsoft.Extensions.Localization` | 11.0.0 | n/a | Error code + FR/EN message |
| Logging | built-in `ILogger`, or `Serilog.AspNetCore` | 11.0.0 / 2026-11-18 | 893 M | Structured logs |

Compared with Fastify, the main difference is that security and jobs come from Microsoft and move in step with the runtime, instead of 5–10 separately maintained npm packages. Compared with Go, there is no equivalent of ASP.NET Core Identity, so password reset, confirmation and lockout would be hand-written.

## 7. Maintenance and handover

- **Setup:** .NET 10 SDK, `dotnet run`, or `docker compose up`. One `.csproj`, no build tooling to configure.
- **Typing:** C# is statically typed with nullable reference types turned on (`<Nullable>enable</Nullable>`), so many mistakes are compile errors. Request and response records are also the OpenAPI schema: one source of truth.
- **Conventions imposed by the platform:** dependency injection, configuration (`appsettings.json` + environment variables), logging and middleware are always done the same way. A .NET developer who joins recognises the layout immediately.
- **Readability:** minimal APIs keep an endpoint in a few lines. What needs explaining is the hidden part (DI lifetimes, middleware order); we document it in `HOWTOCONTRIBUTE.md` with "how to add a connector".
- **Docs:** Microsoft Learn documents every API, versioned per .NET release, with samples.
- **Hiring pool:** C# is used by 27.1 % of developers (SO 2026), less than TypeScript (43.8 %), more than Go (16.5 %).

## 8. Ecosystem health

| | ASP.NET Core / .NET | Node.js + Fastify | Go |
| --- | --- | --- | --- |
| Version we would use | .NET 10 (LTS), patch 10.0.15 of 2026-11-10 | Node 24 LTS + Fastify 5.12.8 (2026-11-02) | Go 1.27.4 |
| Newest line | .NET 11 (STS), 2026-11-10 | Node 26 LTS since 2026-10-28 | Go 1.27 |
| Support policy | LTS = 3 years, STS = 2 years; .NET 10 and 11 both end on **2028-11-14**; patches every month | Even Node versions get ~30 months of LTS (Node 24: until 2028-04-30); Fastify supports its latest major | A Go release is supported until two newer releases exist (about 1 year); two releases a year |
| Release activity | Monthly patch Tuesday | Fastify: 26 releases in 12 months | Steady, two majors a year |
| GitHub | dotnet/aspnetcore: 38.6 k stars, 1,600+ contributors | fastify/fastify: 37.5 k stars, 950+ contributors | golang/go: 140 k stars |
| Backing | Microsoft + .NET Foundation | OpenJS Foundation | Google |

Why .NET 10 and not .NET 11: .NET 10 is the LTS line, it ends on the same day as .NET 11, the exploration already targets `net10.0`, and every package we need has a 10.0.x version. Moving to 11 later only means changing the target framework.

## 9. Team factor

- **The server owner has already worked with .NET / C#.** The server is the critical path of the roadmap (S1–S9 block the clients). Starting with a known stack means the skeleton, OpenAPI and database work in week 1 instead of being learned.
- The second member who works mainly on the server (connectors, OAuth2, hooks) learns C#. The language is close to Java and C++, which Epitech students have practised, and the server owner can review their code.
- Honest counterpoint: with TypeScript/Fastify the web owner could help on the server in the same language. We judge that the built-in security and background features of ASP.NET Core are worth more than that.
- No one has used Go, so Go would have meant learning a language and its ecosystem on the riskiest part of the product.

## 10. Decision

**ASP.NET Core 10 (LTS) with minimal APIs, in C#.** Security (Identity, OIDC, rate limiting, Data Protection) and background work (`BackgroundService`, Quartz on PostgreSQL) come from the platform instead of a mix of third-party packages. The OpenAPI document is generated from the code and written at build time, which gives us a simple contract test in CI. It is among the fastest mainstream stacks in TechEmpower Round 23 and is supported until November 2028. The server owner already knows it.

**Fallback: TypeScript / Fastify**, if OpenAPI generation from minimal APIs cannot express our workflow schema. It shares the language of the web client and has a mature OpenAPI plugin. Go scores slightly higher than Fastify, but it is not the fallback: its gap comes from raw efficiency we do not need, no one knows it, and its OpenAPI support is contract-first, which is the very problem the fallback would have to solve.

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Generated OpenAPI cannot describe polymorphic node configurations (`oneOf`) cleanly | Document transformers; if needed, write that part of the schema by hand; fallback Fastify |
| Team members new to C# misuse DI lifetimes or async | Conventions in `HOWTOCONTRIBUTE.md`, one mandatory review, analyzers (`<TreatWarningsAsErrors>`) |
| EF Core migrations conflict between branches | One owner for migrations (server owner); migrations reviewed like code |
| Hooks run in the same process as the API: a crash stops both | Health check + Docker restart policy; hooks resume from the last stored state (dedup table) |
| Scheduler library choice (Quartz vs Hangfire) costs time | Start with `BackgroundService` + PostgreSQL table; add Quartz only if cron-style schedules are needed |
| No server-rendered pages allowed (subject discourages full-stack) | Minimal APIs only, no MVC views or Razor Pages |

## 12. Sources

- TechEmpower Round 23 results file: https://www.techempower.com/benchmarks/results/round23/ph.json (results page: https://www.techempower.com/benchmarks/#section=data-r23, run status: https://tfb-status.techempower.com/results/91a66052-9d86-446c-b31a-eadbd669ed08)
- TechEmpower repository (archived 2026-03-24): https://github.com/TechEmpower/FrameworkBenchmarks
- .NET release metadata (versions, dates, end of support): https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json
- .NET support policy: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- OpenAPI in ASP.NET Core 10: https://learn.microsoft.com/aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0
- Rate limiting middleware: https://learn.microsoft.com/aspnet/core/performance/rate-limit
- Data Protection: https://learn.microsoft.com/aspnet/core/security/data-protection/introduction
- ASP.NET Core Identity: https://learn.microsoft.com/aspnet/core/security/authentication/identity
- Node.js release schedule: https://github.com/nodejs/Release/blob/main/schedule.json
- Go release history and policy: https://go.dev/doc/devel/release
- Stack Overflow Developer Survey 2026: https://survey.stackoverflow.co/2026/technology/data
- NuGet packages (versions, dates, downloads): https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi (same URL pattern for each package)
- npm: https://www.npmjs.com/package/fastify, https://www.npmjs.com/package/pg-boss, https://www.npmjs.com/package/openid-client
- Go libraries: https://github.com/oapi-codegen/oapi-codegen, https://github.com/riverqueue/river, https://github.com/coreos/go-oidc
- autocannon (load tool used locally): https://github.com/mcollina/autocannon

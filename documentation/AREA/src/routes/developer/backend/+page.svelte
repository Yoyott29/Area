<svelte:head>
  <title>Back end - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="back-end-application-server">Back-end (application server)</h1>
<p><strong>Decision: C# / ASP.NET Core 10 (LTS), minimal APIs.</strong> Runner-up: Go. Fallback: TypeScript / Fastify. Last reviewed: 2026-12-01.</p>
<h2
  id="1-scope-what-the-server-must-do-in-area"
>1. Scope: what the server must do in AREA</h2>
<p>All business logic lives in the server (subject: “Clients & Server”). Concretely it must:</p>
<ul>
<li>serve an <strong>HTTP API described by OpenAPI</strong> (<code>GET /openapi.json</code>; a browsable interface is not served yet), and fail a test when code and description disagree;</li>
<li>handle <strong>local accounts</strong> (register, confirm, log in) and <strong>OpenID Connect</strong> login;</li>
<li>store <strong>OAuth2 delegated tokens</strong> for services (GitHub, Gmail, Google Drive, Google Calendar) and refresh them, encrypted at rest (SEC-CRYPTO);</li>
<li>run <strong>hooks with nobody logged in</strong>: timers, polling and webhooks, without triggering the same event twice;</li>
<li>run the <strong>workflow engine</strong>: a linear chain of nodes, one optional condition with two branches, at least 4 reactions, data substitution like <code>&#123;&#123; trigger.subject &#125;&#125;</code> that never runs user code; retries without duplicate effects (ENG-RETRY);</li>
<li>let us <strong>add a connector without touching the engine</strong> (ENG-EXT) and expose the catalogue in <code>about.json</code>;</li>
<li>expose <code>/health</code> with the state of each dependency (SYS-HEALTH; today only the database is probed, <code>oidc</code> and <code>scheduler</code> report <code>not_configured</code>);</li>
<li>run in Docker Compose next to PostgreSQL (<a
  href="/developer/persistence"
>persistence.md</a>).</li>
</ul>
<h2 id="2-criteria">2. Criteria</h2>
<p>C1 to C5 come from the first version of this document. C6 to C8 were added after review (the old “team experience” criterion becomes the fuller C8). C9 is kept low on purpose.</p>
<table>
<thead>
<tr>
<th>#</th>
<th>Criterion</th>
<th>Weight</th>
<th>Why it matters for us</th>
</tr>
</thead>
<tbody>
<tr>
<td>C1</td>
<td>OpenAPI contract</td>
<td>15 %</td>
<td>Clients and server are built in parallel; the OpenAPI file is the contract and must be tested in CI.</td>
</tr>
<tr>
<td>C2</td>
<td>Security</td>
<td>15 %</td>
<td>Passwords, OIDC, OAuth2 tokens of real accounts, rate limiting, encryption at rest.</td>
</tr>
<tr>
<td>C3</td>
<td>Background work</td>
<td>15 %</td>
<td>Hooks and the engine must run with no client connected, with retries and no duplicates.</td>
</tr>
<tr>
<td>C4</td>
<td>Testability</td>
<td>5 %</td>
<td>Tests on every PR. Low weight: all three options are good here.</td>
</tr>
<tr>
<td>C5</td>
<td><strong>Maintainability / handover</strong></td>
<td>15 %</td>
<td>Typing, conventions imposed by the framework, readability, docs, hiring pool.</td>
</tr>
<tr>
<td>C6</td>
<td><strong>Libraries for our tasks</strong></td>
<td>10 %</td>
<td>OAuth2/OIDC, scheduling, ORM and migrations, HTTP resilience, i18n of errors.</td>
</tr>
<tr>
<td>C7</td>
<td><strong>Alive / support policy</strong></td>
<td>10 %</td>
<td>We need security patches during and after the project.</td>
</tr>
<tr>
<td>C8</td>
<td><strong>Team factor</strong></td>
<td>10 %</td>
<td>The server is the critical path of the roadmap. See section 9.</td>
</tr>
<tr>
<td>C9</td>
<td>Performance</td>
<td>5 %</td>
<td>A few users and hooks polling every few minutes: all options are far above our needs.</td>
</tr>
</tbody>
</table>
<p><strong>How weights were chosen:</strong> the three hard requirements of the subject that are specific to the server (contract, security, background work) get 15 % each, as does handover. Performance gets 5 % because the benchmarks below show every option handles tens of thousands of requests per second, and we need a few per second.</p>
<h2 id="3-options-considered">3. Options considered</h2>
<ul>
<li><strong>C# / ASP.NET Core 10, minimal APIs.</strong> Microsoft’s open-source web framework. OpenAPI generation, authentication (cookies, JWT, OIDC), rate limiting, data protection and background services are part of the platform. Minimal APIs keep endpoints short, without MVC controllers or server-rendered pages.</li>
<li><strong>TypeScript / Node.js + Fastify 5.</strong> Fast Node framework with JSON-schema validation and an official OpenAPI plugin. Same language as the web client. Security, jobs and ORM are separate packages to choose and maintain.</li>
<li><strong>Go (standard <code>net/http</code> + chi).</strong> Small language, fast static binaries, strong standard library for HTTP and crypto. OpenAPI is usually contract-first (generate code from the YAML). Fewer “batteries” for auth and jobs.</li>
</ul>
<p>Not kept: Java/Kotlin Spring Boot (capable, but nobody in the team uses it and it is heavier to start), Python FastAPI (good OpenAPI, weaker typing at scale and no team experience), NestJS (Node with more structure, same trade-offs as Fastify plus more abstraction).</p>
<h2 id="4-comparison">4. Comparison</h2>
<p>Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.</p>
<table>
<thead>
<tr>
<th>Option</th>
<th>C1 OpenAPI (15)</th>
<th>C2 Security (15)</th>
<th>C3 Background (15)</th>
<th>C4 Tests (5)</th>
<th>C5 Handover (15)</th>
<th>C6 Libraries (10)</th>
<th>C7 Alive (10)</th>
<th>C8 Team (10)</th>
<th>C9 Perf (5)</th>
<th><strong>Total</strong></th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>ASP.NET Core 10</strong></td>
<td>4: built-in generator, build-time file for CI; UI needs a package (Scalar)</td>
<td><strong>5</strong>: Identity, OIDC, JWT, rate limiter, Data Protection, <code>AesGcm</code> built in</td>
<td><strong>5</strong>: <code>BackgroundService</code> built in; Quartz/Hangfire store jobs in PostgreSQL</td>
<td>5: <code>WebApplicationFactory</code>, Testcontainers</td>
<td>4: strong typing and conventions; DI and middleware need explaining</td>
<td><strong>5</strong>: first-party packages for most tasks</td>
<td><strong>5</strong>: LTS until 2028-11-14</td>
<td><strong>5</strong>: server owner knows C#</td>
<td>5</td>
<td><strong>4.70</strong></td>
</tr>
<tr>
<td>TypeScript / Fastify</td>
<td>4: <code>@fastify/swagger</code> from JSON schemas</td>
<td>3: rate limit, OIDC (<code>openid-client</code>), crypto are separate packages to assemble</td>
<td>3: BullMQ needs Redis; <code>pg-boss</code> uses PostgreSQL but is a third-party choice</td>
<td>4: Vitest, <code>inject()</code></td>
<td>3: TypeScript strictness is optional; no imposed structure; npm churn</td>
<td>4: huge npm, uneven quality</td>
<td>5: Node 24/26 LTS, Fastify active</td>
<td>3: web owner knows TypeScript, server owner does not</td>
<td>4</td>
<td>3.55</td>
</tr>
<tr>
<td>Go</td>
<td>3: contract-first with <code>oapi-codegen</code> works; code-first is weak</td>
<td>4: excellent crypto stdlib; OIDC via <code>go-oidc</code>, <code>x/oauth2</code></td>
<td>4: goroutines and tickers; <code>river</code> queue on PostgreSQL</td>
<td>5: built-in test tool, fast</td>
<td>4: small language, <code>gofmt</code>; few framework conventions, verbose errors</td>
<td>3: fewer ready-made pieces (no Identity equivalent)</td>
<td>5: two releases a year</td>
<td>1: no one has used Go</td>
<td>5</td>
<td>3.65</td>
</tr>
</tbody>
</table>
<p><strong>Reading the result.</strong> ASP.NET Core leads on security and background work, which are the riskiest parts of AREA, and on the team factor. Without the team factor it still leads (4.67 vs 3.94 for Go and 3.61 for Fastify), so the choice does not rest only on familiarity. Go would be the best pick for raw efficiency (startup, memory), which we do not need.</p>
<h2 id="5-benchmarks">5. Benchmarks</h2>
<h3
  id="51-cited-techempower-framework-benchmarks-round-23"
>5.1 Cited: TechEmpower Framework Benchmarks, Round 23</h3>
<p>Round 23 is the <strong>last</strong> round: the TechEmpower/FrameworkBenchmarks repository was archived on 2026-03-24 (status checked on GitHub). Round 23 data comes from the run of 2025-01-30 on TechEmpower’s “Citrine” hardware. We read the numbers from the official results file (<code>round23/ph.json</code>). Values are the best requests per second over the tested concurrency levels; rank is among all implementations of that test.</p>
<table>
<thead>
<tr>
<th>Implementation (TFB name)</th>
<th>JSON serialization: req/s (rank)</th>
<th>Fortunes (DB query + HTML): req/s (rank)</th>
</tr>
</thead>
<tbody>
<tr>
<td>ASP.NET Core, low-level platform (<code>aspnetcore</code>)</td>
<td>2,546,481 (#55 / 540)</td>
<td>741,878 (#34 / 518)</td>
</tr>
<tr>
<td><strong>ASP.NET Core, minimal APIs (<code>aspnetcore-minimal</code>)</strong>, our style</td>
<td><strong>2,051,573 (#105)</strong></td>
<td><strong>609,967 (#53)</strong></td>
</tr>
<tr>
<td>Fastify (<code>fastify</code>, <code>fastify-postgres</code>)</td>
<td>844,960 (#229)</td>
<td>265,827 (#164)</td>
</tr>
<tr>
<td>Go standard library (<code>go</code>, <code>go-pgx</code>)</td>
<td>388,485 (#336)</td>
<td>155,510 (#236)</td>
</tr>
<tr>
<td>Go + Gin (<code>gin</code>)</td>
<td>498,192 (#311)</td>
<td>110,596 (#286)</td>
</tr>
<tr>
<td>Go + chi (<code>chi</code>)</td>
<td>352,272 (#343)</td>
<td>113,624 (#282)</td>
</tr>
</tbody>
</table>
<p>Limits: TFB code is tuned by each framework’s community, the DB drivers differ (<code>fastify-postgres</code> vs <code>go-pgx</code>), and some Go entries not shown (fasthttp-based) score much higher. The point for us: ASP.NET Core minimal APIs are among the fastest mainstream stacks, so performance is never a reason to leave it.</p>
<h3
  id="52-measured-by-us-hello-world-server-startup-and-memory"
>5.2 Measured by us: hello-world server, startup and memory</h3>
<p>Machine: Intel i7-11800H (16 threads), 15 GB RAM, Debian 13, 2026-12-01.
Servers: one <code>GET /json</code> endpoint returning <code>&#123;"message":"Hello, World!"&#125;</code>, logging off.</p>
<ul>
<li>ASP.NET Core: <code>WebApplication.CreateSlimBuilder</code>, .NET SDK 10.0.404, <code>dotnet publish -c Release</code>, run with <code>dotnet Hello.dll</code>.</li>
<li>Fastify 5.12.8 on Node 22.23.4, one process (no cluster).</li>
<li>Go 1.25.14 <code>net/http</code>, static binary built in the <code>golang:1.25-alpine</code> image and run on the host.
Method: start time = from process launch to first <code>200 OK</code> (polling every 5 ms), 3 runs. Memory = resident set size (RSS) 1 s after start, and after load. Load = <code>autocannon -c 100 -d 10</code> after a 5 s warm-up.</li>
</ul>
<table>
<thead>
<tr>
<th>Server</th>
<th>Startup to first response (3 runs)</th>
<th>RSS idle</th>
<th>RSS after load</th>
<th>Throughput (req/s)</th>
<th>Latency p50 / p99</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>ASP.NET Core 10</strong></td>
<td>145 – 148 ms</td>
<td>69 MB</td>
<td>85 MB</td>
<td>82,451</td>
<td>1 ms / 2 ms</td>
</tr>
<tr>
<td>Fastify 5 (Node 22)</td>
<td>108 – 121 ms</td>
<td>75 MB</td>
<td>104 MB</td>
<td>68,474</td>
<td>1 ms / 2 ms</td>
</tr>
<tr>
<td>Go 1.25</td>
<td>6 – 37 ms</td>
<td>5 MB</td>
<td>15 MB</td>
<td>85,958</td>
<td>1 ms / 2 ms</td>
</tr>
</tbody>
</table>
<p>Honest reading:</p>
<ul>
<li><strong>Throughput is limited by the load tool, not by the servers.</strong> <code>autocannon</code> is a single Node process on the same machine; ASP.NET Core and Go both hit the same ceiling (~82–86 k req/s). Use 5.1 for a real throughput comparison.</li>
<li>Go is clearly lighter: 14x less memory at idle and near-instant start. ASP.NET Core and Node are similar (~70 MB idle, ~150 ms start).</li>
<li>For AREA these are all fine: one server container, startup under a second, memory well under 200 MB.</li>
</ul>
<h3 id="53-measured-by-us-our-exploration">5.3 Measured by us: our exploration</h3>
<p><code>explorations/api</code> (server+web+db+mobile demo in <code>explorations/</code>) is an ASP.NET Core 10 minimal API with EF Core + Npgsql. It serves <code>/openapi/v1.json</code> generated by <code>Microsoft.AspNetCore.OpenApi</code>, a <code>/health</code> endpoint that checks the database, and an <code>about.json</code> skeleton. It shows the OpenAPI generation and the PostgreSQL connection work with very little code.</p>
<h3
  id="54-cited-popularity-and-satisfaction-stack-overflow-developer-survey-2026"
>5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)</h3>
<table>
<thead>
<tr>
<th>Technology</th>
<th>Used by</th>
<th>Admired</th>
</tr>
</thead>
<tbody>
<tr>
<td>ASP.NET Core</td>
<td>19.9 %</td>
<td><strong>58.0 %</strong></td>
</tr>
<tr>
<td>Node.js</td>
<td><strong>46.4 %</strong></td>
<td>46.1 %</td>
</tr>
<tr>
<td>Fastify</td>
<td>3.5 %</td>
<td>42.8 %</td>
</tr>
<tr>
<td>C# (language)</td>
<td>27.1 %</td>
<td>50.0 %</td>
</tr>
<tr>
<td>TypeScript (language)</td>
<td>43.8 %</td>
<td>53.0 %</td>
</tr>
<tr>
<td>Go (language)</td>
<td>16.5 %</td>
<td>49.5 %</td>
</tr>
</tbody>
</table>
<p>ASP.NET Core is the most admired of the three server options. Node/TypeScript has more users, which favours handover; C# is still used by more than a quarter of developers.</p>
<h2
  id="6-libraries-we-will-use-for-our-tasks"
>6. Libraries we will use for our tasks</h2>
<p>Versions and dates checked on NuGet on 2026-12-01. Microsoft packages are released together with each .NET version: we use the <strong>10.0.x</strong> line (latest 10.0.15 runtime, 2026-11-10); 11.0.0 shown below is the newest line, published the same day as .NET 11. Downloads are all-time NuGet totals.</p>
<table>
<thead>
<tr>
<th>Our task</th>
<th>Package</th>
<th>Latest / date</th>
<th>Downloads</th>
<th>Note</th>
</tr>
</thead>
<tbody>
<tr>
<td>OpenAPI document</td>
<td><code>Microsoft.AspNetCore.OpenApi</code></td>
<td>11.0.0 / 2026-11-10</td>
<td>308 M</td>
<td>First-party, <code>AddOpenApi()</code> + <code>MapOpenApi()</code></td>
</tr>
<tr>
<td>OpenAPI file at build time (contract test)</td>
<td><code>Microsoft.Extensions.ApiDescription.Server</code></td>
<td>10.0.x</td>
<td>n/a</td>
<td>Writes <code>openapi.json</code> on build; CI fails if it differs from the committed file</td>
</tr>
<tr>
<td>Browsable API UI</td>
<td><code>Scalar.AspNetCore</code></td>
<td>3.4.0 / 2026-11-30</td>
<td>67.9 M</td>
<td>Not wired yet: <code>/scalar</code> and <code>/swagger-ui/index.html</code> answer 404. Alternative: <code>Swashbuckle.AspNetCore</code> 11.0.1 (UI only)</td>
</tr>
<tr>
<td>Contract and integration tests</td>
<td><code>Microsoft.AspNetCore.Mvc.Testing</code>, <code>xunit.v3</code>, <code>Testcontainers.PostgreSql</code></td>
<td>11.0.0 / 4.0.3 / 4.17.0</td>
<td>474 M / 77 M / 66 M</td>
<td>Real PostgreSQL in tests</td>
</tr>
<tr>
<td>Local accounts (password hashing, email confirmation, lockout)</td>
<td><code>Microsoft.AspNetCore.Identity.EntityFrameworkCore</code></td>
<td>11.0.0 / 2026-11-10</td>
<td>319 M</td>
<td>PBKDF2 hashing, confirmation tokens built in</td>
</tr>
<tr>
<td>OIDC login</td>
<td><code>Microsoft.AspNetCore.Authentication.OpenIdConnect</code>, <code>...JwtBearer</code></td>
<td>11.0.0 / 2026-11-10</td>
<td>708 M</td>
<td>First-party. <code>OpenIddict.AspNetCore</code> 7.10.0 if we issue our own tokens to the mobile app</td>
</tr>
<tr>
<td>OAuth2 for GitHub login</td>
<td><code>AspNet.Security.OAuth.GitHub</code></td>
<td>11.0.0 / 2026-11-10</td>
<td>3.5 M</td>
<td>aspnet-contrib project</td>
</tr>
<tr>
<td>Gmail / Google APIs</td>
<td><code>Google.Apis.Gmail.v1</code></td>
<td>1.78.0 / 2026-11-12</td>
<td>24.8 M</td>
<td>Official Google client. GitHub calls go through a typed <code>HttpClient</code> (<code>Octokit</code> 14.0.0 was last released 2025-01-08)</td>
</tr>
<tr>
<td>Retries and timeouts on outgoing calls</td>
<td><code>Microsoft.Extensions.Http.Resilience</code></td>
<td>11.0.1 / 2026-11-21</td>
<td>213 M</td>
<td>Polly 8 inside; helps ENG-RETRY</td>
</tr>
<tr>
<td>Scheduling hooks</td>
<td><code>BackgroundService</code> (built in), <code>Quartz</code></td>
<td>Quartz 4.9.0 / 2026-11-30</td>
<td>203 M</td>
<td>Quartz stores jobs in PostgreSQL. Alternative: <code>Hangfire.Core</code> 1.8.25 + <code>Hangfire.PostgreSql</code> 1.21.1</td>
</tr>
<tr>
<td>ORM and migrations</td>
<td><code>Microsoft.EntityFrameworkCore</code> + <code>Npgsql.EntityFrameworkCore.PostgreSQL</code></td>
<td>11.0.0 / 2026-11-20</td>
<td>2.8 B / 582 M</td>
<td><code>dotnet ef migrations</code>; <code>jsonb</code> mapping</td>
</tr>
<tr>
<td>Hand-written SQL where needed</td>
<td><code>Dapper</code></td>
<td>2.1.100 / 2026-11-20</td>
<td>850 M</td>
<td>For dedup queries with <code>ON CONFLICT</code> if EF is awkward</td>
</tr>
<tr>
<td>Input validation</td>
<td>built-in minimal API validation, or <code>FluentValidation</code></td>
<td>12.2.0 / 2026-10-10</td>
<td>1.2 B</td>
<td>Validation errors as <code>ProblemDetails</code></td>
</tr>
<tr>
<td>Encryption at rest (SEC-CRYPTO)</td>
<td><code>System.Security.Cryptography.AesGcm</code>, ASP.NET Core Data Protection</td>
<td>built in</td>
<td>n/a</td>
<td>Key outside the database and the repo</td>
</tr>
<tr>
<td>Rate limiting (SEC-AUTH)</td>
<td><code>Microsoft.AspNetCore.RateLimiting</code></td>
<td>built in</td>
<td>n/a</td>
<td>Per-IP and per-user limits on login</td>
</tr>
<tr>
<td>Health checks (SYS-HEALTH)</td>
<td><code>AddHealthChecks()</code> / <code>MapHealthChecks()</code></td>
<td>built in</td>
<td>n/a</td>
<td>One check per dependency</td>
</tr>
<tr>
<td>Translated API errors</td>
<td><code>Microsoft.Extensions.Localization</code></td>
<td>11.0.0</td>
<td>n/a</td>
<td>Error code + FR/EN message</td>
</tr>
<tr>
<td>Logging</td>
<td>built-in <code>ILogger</code>, or <code>Serilog.AspNetCore</code></td>
<td>11.0.0 / 2026-11-18</td>
<td>893 M</td>
<td>Structured logs</td>
</tr>
</tbody>
</table>
<p>Compared with Fastify, the main difference is that security and jobs come from Microsoft and move in step with the runtime, instead of 5–10 separately maintained npm packages. Compared with Go, there is no equivalent of ASP.NET Core Identity, so password reset, confirmation and lockout would be hand-written.</p>
<h2 id="7-maintenance-and-handover">7. Maintenance and handover</h2>
<ul>
<li><strong>Setup:</strong> .NET 10 SDK, <code>dotnet run</code>, or <code>docker compose up</code>. One <code>.csproj</code>, no build tooling to configure.</li>
<li><strong>Typing:</strong> C# is statically typed with nullable reference types turned on (<code>&lt;Nullable&gt;enable&lt;/Nullable&gt;</code>), so many mistakes are compile errors. Request and response records are also the OpenAPI schema: one source of truth.</li>
<li><strong>Conventions imposed by the platform:</strong> dependency injection, configuration (<code>appsettings.json</code> + environment variables), logging and middleware are always done the same way. A .NET developer who joins recognises the layout immediately.</li>
<li><strong>Readability:</strong> minimal APIs keep an endpoint in a few lines. What needs explaining is the hidden part (DI lifetimes, middleware order); we document it in <code>HOWTOCONTRIBUTE.md</code> with “how to add a connector”.</li>
<li><strong>Docs:</strong> Microsoft Learn documents every API, versioned per .NET release, with samples.</li>
<li><strong>Hiring pool:</strong> C# is used by 27.1 % of developers (SO 2026), less than TypeScript (43.8 %), more than Go (16.5 %).</li>
</ul>
<h2 id="8-ecosystem-health">8. Ecosystem health</h2>
<table>
<thead>
<tr>
<th></th>
<th>ASP.NET Core / .NET</th>
<th>Node.js + Fastify</th>
<th>Go</th>
</tr>
</thead>
<tbody>
<tr>
<td>Version we would use</td>
<td>.NET 10 (LTS), patch 10.0.15 of 2026-11-10</td>
<td>Node 24 LTS + Fastify 5.12.8 (2026-11-02)</td>
<td>Go 1.27.4</td>
</tr>
<tr>
<td>Newest line</td>
<td>.NET 11 (STS), 2026-11-10</td>
<td>Node 26 LTS since 2026-10-28</td>
<td>Go 1.27</td>
</tr>
<tr>
<td>Support policy</td>
<td>LTS = 3 years, STS = 2 years; .NET 10 and 11 both end on <strong>2028-11-14</strong>; patches every month</td>
<td>Even Node versions get ~30 months of LTS (Node 24: until 2028-04-30); Fastify supports its latest major</td>
<td>A Go release is supported until two newer releases exist (about 1 year); two releases a year</td>
</tr>
<tr>
<td>Release activity</td>
<td>Monthly patch Tuesday</td>
<td>Fastify: 26 releases in 12 months</td>
<td>Steady, two majors a year</td>
</tr>
<tr>
<td>GitHub</td>
<td>dotnet/aspnetcore: 38.6 k stars, 1,600+ contributors</td>
<td>fastify/fastify: 37.5 k stars, 950+ contributors</td>
<td>golang/go: 140 k stars</td>
</tr>
<tr>
<td>Backing</td>
<td>Microsoft + .NET Foundation</td>
<td>OpenJS Foundation</td>
<td>Google</td>
</tr>
</tbody>
</table>
<p>Why .NET 10 and not .NET 11: .NET 10 is the LTS line, it ends on the same day as .NET 11, the exploration already targets <code>net10.0</code>, and every package we need has a 10.0.x version. Moving to 11 later only means changing the target framework.</p>
<h2 id="9-team-factor">9. Team factor</h2>
<ul>
<li><strong>The server owner has already worked with .NET / C#.</strong> The server is the critical path of the roadmap (S1–S9 block the clients). Starting with a known stack means the skeleton, OpenAPI and database work in week 1 instead of being learned.</li>
<li>The second member who works mainly on the server (connectors, OAuth2, hooks) learns C#. The language is close to Java and C++, which Epitech students have practised, and the server owner can review their code.</li>
<li>Honest counterpoint: with TypeScript/Fastify the web owner could help on the server in the same language. We judge that the built-in security and background features of ASP.NET Core are worth more than that.</li>
<li>No one has used Go, so Go would have meant learning a language and its ecosystem on the riskiest part of the product.</li>
</ul>
<h2 id="10-decision">10. Decision</h2>
<p><strong>ASP.NET Core 10 (LTS) with minimal APIs, in C#.</strong> Security (Identity, OIDC, rate limiting, Data Protection) and background work (<code>BackgroundService</code>, Quartz on PostgreSQL) come from the platform instead of a mix of third-party packages. The OpenAPI document is generated from the code and written at build time, which gives us a simple contract test in CI. It is among the fastest mainstream stacks in TechEmpower Round 23 and is supported until November 2028. The server owner already knows it.</p>
<p><strong>Fallback: TypeScript / Fastify</strong>, if OpenAPI generation from minimal APIs cannot express our workflow schema. It shares the language of the web client and has a mature OpenAPI plugin. Go scores slightly higher than Fastify, but it is not the fallback: its gap comes from raw efficiency we do not need, no one knows it, and its OpenAPI support is contract-first, which is the very problem the fallback would have to solve.</p>
<h2 id="11-risks-and-mitigations">11. Risks and mitigations</h2>
<table>
<thead>
<tr>
<th>Risk</th>
<th>Mitigation</th>
</tr>
</thead>
<tbody>
<tr>
<td>Generated OpenAPI cannot describe polymorphic node configurations (<code>oneOf</code>) cleanly</td>
<td>Document transformers; if needed, write that part of the schema by hand; fallback Fastify</td>
</tr>
<tr>
<td>Team members new to C# misuse DI lifetimes or async</td>
<td>Conventions in <code>HOWTOCONTRIBUTE.md</code>, one mandatory review, analyzers (<code>&lt;TreatWarningsAsErrors&gt;</code>)</td>
</tr>
<tr>
<td>EF Core migrations conflict between branches</td>
<td>One owner for migrations (server owner); migrations reviewed like code</td>
</tr>
<tr>
<td>Hooks run in the same process as the API: a crash stops both</td>
<td>Health check + Docker restart policy; hooks resume from the last stored state (dedup table)</td>
</tr>
<tr>
<td>Scheduler library choice (Quartz vs Hangfire) costs time</td>
<td>Start with <code>BackgroundService</code> + PostgreSQL table; add Quartz only if cron-style schedules are needed</td>
</tr>
<tr>
<td>No server-rendered pages allowed (subject discourages full-stack)</td>
<td>Minimal APIs only, no MVC views or Razor Pages</td>
</tr>
</tbody>
</table>
<h2 id="12-sources">12. Sources</h2>
<ul>
<li>TechEmpower Round 23 results file: <a
  href="https://www.techempower.com/benchmarks/results/round23/ph.json"
  rel="nofollow"
>https://www.techempower.com/benchmarks/results/round23/ph.json</a> (results page: <a
  href="https://www.techempower.com/benchmarks/#section=data-r23"
  rel="nofollow"
>https://www.techempower.com/benchmarks/#section=data-r23</a>, run status: <a
  href="https://tfb-status.techempower.com/results/91a66052-9d86-446c-b31a-eadbd669ed08"
  rel="nofollow"
>https://tfb-status.techempower.com/results/91a66052-9d86-446c-b31a-eadbd669ed08</a>)</li>
<li>TechEmpower repository (archived 2026-03-24): <a
  href="https://github.com/TechEmpower/FrameworkBenchmarks"
  rel="nofollow"
>https://github.com/TechEmpower/FrameworkBenchmarks</a></li>
<li>.NET release metadata (versions, dates, end of support): <a
  href="https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json"
  rel="nofollow"
>https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json</a></li>
<li>.NET support policy: <a
  href="https://dotnet.microsoft.com/platform/support/policy/dotnet-core"
  rel="nofollow"
>https://dotnet.microsoft.com/platform/support/policy/dotnet-core</a></li>
<li>OpenAPI in ASP.NET Core 10: <a
  href="https://learn.microsoft.com/aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0"
  rel="nofollow"
>https://learn.microsoft.com/aspnet/core/fundamentals/openapi/overview?view=aspnetcore-10.0</a></li>
<li>Rate limiting middleware: <a
  href="https://learn.microsoft.com/aspnet/core/performance/rate-limit"
  rel="nofollow"
>https://learn.microsoft.com/aspnet/core/performance/rate-limit</a></li>
<li>Data Protection: <a
  href="https://learn.microsoft.com/aspnet/core/security/data-protection/introduction"
  rel="nofollow"
>https://learn.microsoft.com/aspnet/core/security/data-protection/introduction</a></li>
<li>ASP.NET Core Identity: <a
  href="https://learn.microsoft.com/aspnet/core/security/authentication/identity"
  rel="nofollow"
>https://learn.microsoft.com/aspnet/core/security/authentication/identity</a></li>
<li>Node.js release schedule: <a
  href="https://github.com/nodejs/Release/blob/main/schedule.json"
  rel="nofollow"
>https://github.com/nodejs/Release/blob/main/schedule.json</a></li>
<li>Go release history and policy: <a
  href="https://go.dev/doc/devel/release"
  rel="nofollow"
>https://go.dev/doc/devel/release</a></li>
<li>Stack Overflow Developer Survey 2026: <a
  href="https://survey.stackoverflow.co/2026/technology/data"
  rel="nofollow"
>https://survey.stackoverflow.co/2026/technology/data</a></li>
<li>NuGet packages (versions, dates, downloads): <a
  href="https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi"
  rel="nofollow"
>https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi</a> (same URL pattern for each package)</li>
<li>npm: <a
  href="https://www.npmjs.com/package/fastify"
  rel="nofollow"
>https://www.npmjs.com/package/fastify</a>, <a
  href="https://www.npmjs.com/package/pg-boss"
  rel="nofollow"
>https://www.npmjs.com/package/pg-boss</a>, <a
  href="https://www.npmjs.com/package/openid-client"
  rel="nofollow"
>https://www.npmjs.com/package/openid-client</a></li>
<li>Go libraries: <a
  href="https://github.com/oapi-codegen/oapi-codegen"
  rel="nofollow"
>https://github.com/oapi-codegen/oapi-codegen</a>, <a
  href="https://github.com/riverqueue/river"
  rel="nofollow"
>https://github.com/riverqueue/river</a>, <a
  href="https://github.com/coreos/go-oidc"
  rel="nofollow"
>https://github.com/coreos/go-oidc</a></li>
<li>autocannon (load tool used locally): <a
  href="https://github.com/mcollina/autocannon"
  rel="nofollow"
>https://github.com/mcollina/autocannon</a></li>
</ul>
</article>

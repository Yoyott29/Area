<svelte:head>
  <title>Persistence - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="persistence">Persistence</h1>
<p><strong>Decision: PostgreSQL 19.</strong> Runner-up: SQLite. Last reviewed: 2026-12-07.</p>
<h2
  id="1-scope-what-the-database-must-do-in-area"
>1. Scope: what the database must do in AREA</h2>
<p>The database is the memory of a product that runs on its own. It stores:</p>
<ul>
<li><strong>users</strong> and their <strong>linked external identities</strong> (OIDC), with password hashes;</li>
<li><strong>service connections</strong> with OAuth2 access and refresh tokens, <strong>encrypted</strong> (SEC-CRYPTO);</li>
<li><strong>workflows</strong>: an ordered list of nodes, each with its own parameters (a Gmail filter, a Discord channel, a condition…);</li>
<li><strong>executions</strong> and their steps, so users can see what happened and failed runs can be replayed (ENG-RETRY);</li>
<li><strong>seen events</strong> per hook, so the same mail or issue never triggers a workflow twice (requirement “Hooks”).</li>
</ul>
<p>The API, the hook runner and the engine write at the same time. Everything runs in Docker Compose and must survive a restart.</p>
<h2 id="2-criteria">2. Criteria</h2>
<p>C1 to C5 come from the first version of this document. C6 to C9 were added after review.</p>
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
<td>Integrity and transactions</td>
<td>20 %</td>
<td>A run, its steps and the “event seen” mark must be written together or not at all.</td>
</tr>
<tr>
<td>C2</td>
<td>Deduplication</td>
<td>15 %</td>
<td>It is a requirement that the same occurrence is not treated as new forever.</td>
</tr>
<tr>
<td>C3</td>
<td>Flexible configuration</td>
<td>10 %</td>
<td>Each node type has different parameters; we add node types often (ENG-EXT).</td>
</tr>
<tr>
<td>C4</td>
<td>Concurrent writers</td>
<td>15 %</td>
<td>Hooks, engine and API write at the same moment.</td>
</tr>
<tr>
<td>C5</td>
<td>Operations</td>
<td>5 %</td>
<td>One more container to run, back up and restore.</td>
</tr>
<tr>
<td>C6</td>
<td><strong>Maintainability / handover</strong></td>
<td>10 %</td>
<td>A newcomer must understand the data model: explicit schema, migrations, standard SQL.</td>
</tr>
<tr>
<td>C7</td>
<td><strong>Libraries for our tasks</strong></td>
<td>10 %</td>
<td>.NET driver, ORM with migrations, job storage, test containers.</td>
</tr>
<tr>
<td>C8</td>
<td><strong>Alive / support policy</strong></td>
<td>5 %</td>
<td>Security fixes for the whole project and after. Low weight: all three are very active.</td>
</tr>
<tr>
<td>C9</td>
<td><strong>Team factor</strong></td>
<td>10 %</td>
<td>Everyone has already used a SQL database. See section 9.</td>
</tr>
</tbody>
</table>
<p><strong>How weights were chosen:</strong> correctness comes first (C1, C2, C4 = 50 %), because a lost or duplicated event is a visible bug in an automation product. Operations and support get 5 % each because all options are easy to run in Docker and all are maintained.</p>
<h2 id="3-options-considered">3. Options considered</h2>
<ul>
<li><strong>PostgreSQL.</strong> Client/server relational database. Transactions, foreign keys, unique constraints, <code>INSERT ... ON CONFLICT</code>, and <code>jsonb</code> columns that can be indexed and queried.</li>
<li><strong>SQLite.</strong> Embedded database in a single file, no server. Full SQL and transactions, JSON functions, but <strong>one writer at a time</strong> per database file.</li>
<li><strong>MongoDB.</strong> Document database. Flexible documents, unique indexes. Multi-document transactions need a replica set.</li>
</ul>
<p>Not kept: MySQL/MariaDB (would work, but PostgreSQL has better JSON support and the same operational cost), Redis as the main store (no relational integrity, data in memory).</p>
<h2 id="4-comparison">4. Comparison</h2>
<p>Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.</p>
<table>
<thead>
<tr>
<th>Option</th>
<th>C1 Integrity (20)</th>
<th>C2 Dedup (15)</th>
<th>C3 Flexible (10)</th>
<th>C4 Concurrency (15)</th>
<th>C5 Ops (5)</th>
<th>C6 Handover (10)</th>
<th>C7 Libraries (10)</th>
<th>C8 Alive (5)</th>
<th>C9 Team (10)</th>
<th><strong>Total</strong></th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>PostgreSQL</strong></td>
<td>5: transactions, foreign keys, checks</td>
<td>5: unique constraint + <code>ON CONFLICT DO NOTHING</code> (measured, 5.1)</td>
<td>5: <code>jsonb</code>, indexable</td>
<td><strong>5</strong>: many writers, row locks, <code>SKIP LOCKED</code></td>
<td>4: one container, <code>pg_dump</code></td>
<td>5: explicit schema, standard SQL, EF migrations</td>
<td>5: Npgsql, EF Core, Quartz/Hangfire storage</td>
<td>5: 5-year support per major</td>
<td><strong>5</strong>: everyone knows SQL</td>
<td><strong>4.95</strong></td>
</tr>
<tr>
<td>SQLite</td>
<td>5: transactions, foreign keys</td>
<td>5: same unique constraint</td>
<td>3: JSON functions, no <code>jsonb</code>-style index</td>
<td><strong>2</strong>: one writer at a time; without a busy timeout about 80 % of writes failed (5.1)</td>
<td>5: a file, no server</td>
<td>4: SQL, but limited <code>ALTER TABLE</code></td>
<td>4: EF Core provider; job stores less used</td>
<td>5: supported to 2050</td>
<td>4: SQL known</td>
<td>4.05</td>
</tr>
<tr>
<td>MongoDB</td>
<td>3: multi-document transactions need a replica set</td>
<td>4: unique index</td>
<td><strong>5</strong>: native documents</td>
<td>4: good</td>
<td>3: replica set config, SSPL licence</td>
<td>3: schema is implicit in code; relations rebuilt by hand</td>
<td>3: good driver; EF Core provider without migrations</td>
<td>5: 9.0 released 2026-09</td>
<td>2: no one has used it</td>
<td>3.50</td>
</tr>
</tbody>
</table>
<p><strong>Reading the result.</strong> PostgreSQL is the only option with no weak point. SQLite is a serious second choice for a single-process app, but our hook runner and API write concurrently. MongoDB’s flexibility is real, but <code>jsonb</code> gives us the same flexibility for node parameters while keeping relations (user → connections → workflows → executions) safe. Without the team factor, the order stays the same (4.94 / 4.06 / 3.67).</p>
<h2 id="5-benchmarks">5. Benchmarks</h2>
<h3
  id="51-measured-by-us-concurrent-writers-and-deduplication"
>5.1 Measured by us: concurrent writers and deduplication</h3>
<p>This test reproduces the hook problem: several workers see the same events and try to record them.</p>
<p>Machine: Intel i7-11800H, 15 GB RAM, Debian 13, Node 22.23.4, 2026-12-01.
Setup: table <code>seen_events(hook_id, external_id, payload, ...)</code> with <code>UNIQUE(hook_id, external_id)</code>. <strong>8 separate processes</strong> each insert the <strong>same 5,000 event ids</strong> (40,000 attempts, 5,000 unique), one transaction per insert, with <code>INSERT ... ON CONFLICT DO NOTHING</code>. Run twice.</p>
<ul>
<li>PostgreSQL 17.11 (<code>postgres:17-alpine</code> container), driver <code>pg</code> 8.</li>
<li>SQLite 3.53.4 (Node’s built-in <code>node:sqlite</code>), WAL mode, file on tmpfs.</li>
</ul>
<p>The numbers below were measured on 2026-12-01, on PostgreSQL 17.11, before the team moved to 19. The same schema applies unchanged on PostgreSQL 19.0 (measured 2026-12-07: 10 tables, 6 unique constraints, no errors), and the concurrent-writer claim is now carried by <code>Area.Api.Tests/DatabaseTests</code>, which runs against a real PostgreSQL container in CI rather than a one-off script.</p>
<table>
<thead>
<tr>
<th>Database</th>
<th>Setting</th>
<th>Rows stored (expected 5,000)</th>
<th>Duplicates skipped</th>
<th>Errors</th>
<th>Result</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>PostgreSQL 17</strong></td>
<td>default</td>
<td><strong>5,000 / 5,000</strong> (both runs)</td>
<td>35,000</td>
<td><strong>0</strong></td>
<td>Correct</td>
</tr>
<tr>
<td>SQLite (WAL)</td>
<td><code>busy_timeout = 0</code> (default)</td>
<td>4,218 and 3,969</td>
<td>4,400 and 3,404</td>
<td><strong>31,382 and 32,627</strong> <code>SQLITE_BUSY</code></td>
<td><strong>Events lost</strong> unless the app retries</td>
</tr>
<tr>
<td>SQLite (WAL)</td>
<td><code>busy_timeout = 5000 ms</code></td>
<td>5,000 / 5,000</td>
<td>35,000</td>
<td>0</td>
<td>Correct: writers wait in line</td>
</tr>
</tbody>
</table>
<p>What we learn:</p>
<ul>
<li>A <strong>unique constraint</strong> gives exact deduplication in both databases, even with 8 concurrent writers. This is the mechanism we will use for hooks.</li>
<li>SQLite accepts only one writer at a time. With default settings, about 80 % of concurrent writes failed. A busy timeout fixes it by making writers queue, which is fine at small scale but is one more setting that, if forgotten, silently loses events.</li>
<li>Speed is <strong>not</strong> comparable here: the SQLite file was in memory (tmpfs, no disk sync), while each PostgreSQL insert was a network round trip plus a disk sync through Docker (about 60 s for 40,000 single-row transactions). We do not draw a speed conclusion from it.</li>
</ul>
<h3
  id="52-cited-what-each-vendor-documents-about-concurrency"
>5.2 Cited: what each vendor documents about concurrency</h3>
<ul>
<li>SQLite, “Appropriate Uses For SQLite”: “SQLite supports an unlimited number of simultaneous readers, but it will only allow one writer at any instant in time.” And: “If many threads and/or processes need to write the database at the same instant (and they cannot queue up and take turns) then it is best to select a database engine that supports that capability, which always means a client/server database engine.”</li>
<li>MongoDB, “Production Considerations (Transactions)”: standalone deployments “do not support transactions. To use transactions, your deployment must be a multiple node replica set.” By default a transaction must run in less than one minute.</li>
</ul>
<p>We looked for a recent, independent and reproducible benchmark of PostgreSQL <code>jsonb</code> against MongoDB. The ones we found are old (2019–2020) or sponsored by a vendor, so we do not use them. At our scale (thousands of rows, not millions), raw speed does not decide.</p>
<h3 id="53-measured-by-us-our-exploration">5.3 Measured by us: our exploration</h3>
<p><code>explorations/</code> (server+web+db+mobile demo, runs with <code>docker compose up --build</code>) runs PostgreSQL in Docker Compose with the ASP.NET Core API (<code>explorations/api</code>, <code>explorations/db</code>). The API connects through EF Core + Npgsql, creates its table at startup, and <code>/health</code> reports whether the database is reachable. In the real project, <code>EnsureCreated()</code> is replaced by EF Core migrations.</p>
<h3
  id="54-cited-popularity-and-satisfaction-stack-overflow-developer-survey-2026"
>5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)</h3>
<table>
<thead>
<tr>
<th>Database</th>
<th>Used by</th>
<th>Admired</th>
</tr>
</thead>
<tbody>
<tr>
<td>PostgreSQL</td>
<td><strong>57.9 %</strong></td>
<td><strong>62.3 %</strong></td>
</tr>
<tr>
<td>SQLite</td>
<td>42.1 %</td>
<td>56.4 %</td>
</tr>
<tr>
<td>MySQL</td>
<td>35.1 %</td>
<td>38.2 %</td>
</tr>
<tr>
<td>MongoDB</td>
<td>19.0 %</td>
<td>38.5 %</td>
</tr>
</tbody>
</table>
<p>PostgreSQL is both the most used and the most admired database in the survey, which helps handover: most developers who join can read and change it.</p>
<h2
  id="6-libraries-we-will-use-for-our-tasks"
>6. Libraries we will use for our tasks</h2>
<p>Versions checked on NuGet / Docker Hub on 2026-12-01. We use the 10.0.x line of the .NET packages to match .NET 10 (<a
  href="/developer/backend"
>backend.md</a>).</p>
<table>
<thead>
<tr>
<th>Our task</th>
<th>Package / tool</th>
<th>Latest / date</th>
<th>Note</th>
</tr>
</thead>
<tbody>
<tr>
<td>Driver</td>
<td><code>Npgsql</code></td>
<td>11.0.0 / 2026-11-20 (1.16 B downloads)</td>
<td>Official .NET driver, async, supports <code>jsonb</code> and arrays</td>
</tr>
<tr>
<td>ORM and migrations</td>
<td><code>Npgsql.EntityFrameworkCore.PostgreSQL</code></td>
<td>11.0.0 / 2026-11-20 (582 M)</td>
<td><code>dotnet ef migrations add</code> / <code>database update</code>; maps C# types to <code>jsonb</code></td>
</tr>
<tr>
<td>Hand-written SQL</td>
<td><code>Dapper</code></td>
<td>2.1.100 / 2026-11-20 (850 M)</td>
<td>For <code>INSERT ... ON CONFLICT</code> and <code>FOR UPDATE SKIP LOCKED</code> queries</td>
</tr>
<tr>
<td>Job storage</td>
<td><code>Quartz</code> (ADO store) or <code>Hangfire.PostgreSql</code></td>
<td>4.9.0 / 2026-11-30; 1.21.1 / 2026-02-11</td>
<td>Scheduler state survives restarts, no Redis needed</td>
</tr>
<tr>
<td>Tests with a real database</td>
<td><code>Testcontainers.PostgreSql</code></td>
<td>4.17.0 / 2026-11-16 (66 M)</td>
<td>Starts a throw-away PostgreSQL per test run</td>
</tr>
<tr>
<td>Backup and restore</td>
<td><code>pg_dump</code> / <code>pg_restore</code></td>
<td>ship with PostgreSQL</td>
<td>Scripted in Compose, documented in <code>README.md</code></td>
</tr>
<tr>
<td>Health check</td>
<td><code>NpgsqlConnection</code> open + <code>SELECT 1</code></td>
<td>built in</td>
<td>Used by <code>/health</code> (SYS-HEALTH)</td>
</tr>
</tbody>
</table>
<p>Key PostgreSQL features we rely on: <code>UNIQUE</code> constraints and <code>ON CONFLICT DO NOTHING</code> (dedup), <code>jsonb</code> with GIN indexes (node parameters), <code>FOR UPDATE SKIP LOCKED</code> (several workers take jobs without collision), foreign keys with <code>ON DELETE CASCADE</code> (deleting a user removes their connections and workflows), and per-role grants (the app user cannot drop tables).</p>
<h2 id="7-maintenance-and-handover">7. Maintenance and handover</h2>
<ul>
<li><strong>The schema is the documentation.</strong> Tables, foreign keys and constraints show the model; a newcomer can read it with any SQL client. In MongoDB this knowledge would live only in the C# code.</li>
<li><strong>Migrations are code.</strong> Each change is an EF Core migration file in Git, reviewed in a PR, applied automatically at startup or by a command.</li>
<li><strong>Standard SQL.</strong> Everything we use is in the PostgreSQL docs; no proprietary query language.</li>
<li><strong>Persistence model doc.</strong> A first proposal (tables, diagram, dedup rule, tested SQL) is in <a
  href="/developer/database"
>architecture/database.md</a>; task S9 finalises it, as the requirements demand.</li>
<li><strong>Operations.</strong> One official Docker image, one volume, one <code>pg_dump</code> command for backups.</li>
</ul>
<h2 id="8-ecosystem-health">8. Ecosystem health</h2>
<table>
<thead>
<tr>
<th></th>
<th>PostgreSQL</th>
<th>SQLite</th>
<th>MongoDB</th>
</tr>
</thead>
<tbody>
<tr>
<td>Latest</td>
<td>19.0 (2026-11-19); 18.7 current minor of 18</td>
<td>3.54.1 (2026-10-16); patches to older branches 2026-11-13</td>
<td>9.0 (September 2026)</td>
</tr>
<tr>
<td>Version we would use</td>
<td><strong>18</strong> (first release 2025-09-25, supported to <strong>2030-11-14</strong>)</td>
<td>n/a</td>
<td>n/a</td>
</tr>
<tr>
<td>Support policy</td>
<td>5 years per major; minor releases at least every 3 months</td>
<td>Long-term support announced to 2050</td>
<td>9.0 supported to 2031-10-31</td>
</tr>
<tr>
<td>Licence</td>
<td>PostgreSQL licence (permissive)</td>
<td>Public domain</td>
<td>SSPL (server), not OSI-approved</td>
</tr>
<tr>
<td>Activity (GitHub mirror)</td>
<td>postgres/postgres: 23 k stars, commits daily</td>
<td>sqlite/sqlite: 11.2 k stars, commits daily</td>
<td>mongodb/mongo: 28.8 k stars, commits daily</td>
</tr>
</tbody>
</table>
<p>Why 18 and not 19: 19.0 is 12 days old; we take the previous major, which has 7 minor releases of fixes and is supported for four more years. Moving to 19 later is a <code>pg_upgrade</code> or a dump and restore.</p>
<h2 id="9-team-factor">9. Team factor</h2>
<ul>
<li><strong>Every team member has already used a SQL database.</strong> Writing a query, reading a schema or debugging a constraint error needs no training. PostgreSQL is the most common SQL server today (57.9 % of respondents in the SO 2026 survey).</li>
<li>The server owner’s .NET background matches the PostgreSQL + EF Core + Npgsql combination, which is a standard pairing with good documentation.</li>
<li>No one has used MongoDB. Its modelling (embedding vs referencing, no joins by default) is a new way of thinking we would learn during the MVP, on the part where bugs lose data.</li>
</ul>
<h2 id="10-decision">10. Decision</h2>
<p><strong>PostgreSQL 19.</strong> Unique constraints give exact deduplication of hook events, even with concurrent writers (measured). <code>jsonb</code> stores node parameters flexibly without giving up foreign keys between users, connections, workflows and executions. Concurrent writers are handled by the database, not by retry settings in our code. Everyone in the team knows SQL, and it is the most used and most admired database in the latest survey.</p>
<p><strong>Fallback: SQLite</strong> (with WAL and a busy timeout) only if we had to drop the database container, for example for a very small demo. It keeps the same SQL and EF Core code.</p>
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
<td>One more container to run and back up</td>
<td>Official image, named volume, <code>pg_dump</code> script and restore test documented in <code>README.md</code></td>
</tr>
<tr>
<td>OAuth tokens leak through a database dump</td>
<td>Tokens encrypted with AES-GCM before storage, key outside the database and the repo (SEC-CRYPTO); app user with minimal grants</td>
</tr>
<tr>
<td><code>jsonb</code> becomes a dumping ground with no structure</td>
<td>Each node type declares its parameter schema (ENG-EXT); validated when the workflow is saved</td>
</tr>
<tr>
<td>Migration conflicts between branches</td>
<td>One migration owner; migrations reviewed like code</td>
</tr>
<tr>
<td>Hooks and engine compete for the same rows</td>
<td><code>FOR UPDATE SKIP LOCKED</code> for job pickup, unique constraint for events</td>
</tr>
<tr>
<td>Database not ready when the API starts</td>
<td>Compose health check on PostgreSQL + retry at startup (already in the exploration)</td>
</tr>
</tbody>
</table>
<h2 id="12-sources">12. Sources</h2>
<ul>
<li>PostgreSQL versioning policy and supported versions: <a
  href="https://www.postgresql.org/support/versioning/"
  rel="nofollow"
>https://www.postgresql.org/support/versioning/</a></li>
<li>PostgreSQL JSON types: <a
  href="https://www.postgresql.org/docs/current/datatype-json.html"
  rel="nofollow"
>https://www.postgresql.org/docs/current/datatype-json.html</a></li>
<li>PostgreSQL <code>INSERT ... ON CONFLICT</code>: <a
  href="https://www.postgresql.org/docs/current/sql-insert.html"
  rel="nofollow"
>https://www.postgresql.org/docs/current/sql-insert.html</a></li>
<li>SQLite, Appropriate Uses: <a
  href="https://www.sqlite.org/whentouse.html"
  rel="nofollow"
>https://www.sqlite.org/whentouse.html</a></li>
<li>SQLite release history: <a
  href="https://sqlite.org/chronology.html"
  rel="nofollow"
>https://sqlite.org/chronology.html</a> ; long-term support: <a
  href="https://sqlite.org/lts.html"
  rel="nofollow"
>https://sqlite.org/lts.html</a></li>
<li>MongoDB transactions in production: <a
  href="https://www.mongodb.com/docs/manual/core/transactions-production-consideration/"
  rel="nofollow"
>https://www.mongodb.com/docs/manual/core/transactions-production-consideration/</a></li>
<li>MongoDB lifecycle dates: <a
  href="https://www.mongodb.com/legal/support-policy/lifecycles"
  rel="nofollow"
>https://www.mongodb.com/legal/support-policy/lifecycles</a></li>
<li>MongoDB SSPL: <a
  href="https://www.mongodb.com/legal/licensing/server-side-public-license"
  rel="nofollow"
>https://www.mongodb.com/legal/licensing/server-side-public-license</a></li>
<li>Npgsql EF Core JSON mapping: <a
  href="https://www.npgsql.org/efcore/mapping/json.html"
  rel="nofollow"
>https://www.npgsql.org/efcore/mapping/json.html</a></li>
<li>Stack Overflow Developer Survey 2026: <a
  href="https://survey.stackoverflow.co/2026/technology/data"
  rel="nofollow"
>https://survey.stackoverflow.co/2026/technology/data</a></li>
<li>NuGet packages: <a
  href="https://www.nuget.org/packages/Npgsql"
  rel="nofollow"
>https://www.nuget.org/packages/Npgsql</a>, <a
  href="https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL"
  rel="nofollow"
>https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL</a>, <a
  href="https://www.nuget.org/packages/Testcontainers.PostgreSql"
  rel="nofollow"
>https://www.nuget.org/packages/Testcontainers.PostgreSql</a></li>
<li>GitHub mirrors: <a
  href="https://github.com/postgres/postgres"
  rel="nofollow"
>https://github.com/postgres/postgres</a>, <a
  href="https://github.com/sqlite/sqlite"
  rel="nofollow"
>https://github.com/sqlite/sqlite</a>, <a
  href="https://github.com/mongodb/mongo"
  rel="nofollow"
>https://github.com/mongodb/mongo</a></li>
</ul>
</article>

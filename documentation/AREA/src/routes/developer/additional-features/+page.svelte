<svelte:head>
  <title>Additional features - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="additional-features">Additional features</h1>
<p>Rule: <strong>at least 8 points</strong> (2 × 4 members). A feature counts only if every acceptance criterion works live. The selection can be changed once, at the MVP.</p>
<h2 id="selection-11-points">Selection: 11 points</h2>
<table>
<thead>
<tr>
<th>Feature</th>
<th>Pts</th>
<th>Owner</th>
<th>Goal</th>
<th>Why we chose it</th>
</tr>
</thead>
<tbody>
<tr>
<td>ENG-EXT</td>
<td>2</td>
<td>Server</td>
<td>Add a connector without touching the engine</td>
<td>We need many connectors; learn to design a stable abstraction</td>
</tr>
<tr>
<td>ENG-RETRY</td>
<td>2</td>
<td>Server</td>
<td>Retry failed steps without running a reaction twice, replay failed runs</td>
<td>Third-party APIs fail; learn idempotency</td>
</tr>
<tr>
<td>SEC-CRYPTO</td>
<td>2</td>
<td>Flexible</td>
<td>OAuth tokens encrypted in the database, key outside the repo</td>
<td>Tokens are our most sensitive data; learn key management</td>
</tr>
<tr>
<td>SYS-HEALTH</td>
<td>1</td>
<td>Flexible</td>
<td><code>/health</code> says which dependency is down</td>
<td>Learn timeouts and service monitoring</td>
</tr>
<tr>
<td>SEC-AUTH</td>
<td>2</td>
<td>Mobile</td>
<td>Secure login (PKCE, rate limits, redirect allow list), shown on mobile too</td>
<td>Learn how OAuth2 login is attacked, on mobile</td>
</tr>
<tr>
<td>SEC-DEPS</td>
<td>1</td>
<td>Web</td>
<td>Vulnerable dependencies block the PR in CI</td>
<td>Three codebases with many packages; learn supply chain risk</td>
</tr>
<tr>
<td>ENG-ADR</td>
<td>1</td>
<td>Web</td>
<td>3 architecture decision records, one on the workflow engine</td>
<td>Learn to write and defend trade-offs</td>
</tr>
</tbody>
</table>
<p>3 points of margin, three domains (engineering, security, systems), every member owns a part.</p>
<h2 id="at-the-mvp">At the MVP</h2>
<p>At least 4 points must show progress. Target: <strong>ENG-EXT, SEC-CRYPTO, SYS-HEALTH, SEC-DEPS (6 points)</strong>. The rest is finished for the final product.</p>
<h2 id="status">Status on 14/12 (Defense 2)</h2>
<table>
<thead>
<tr><th>Feature</th><th>Pts</th><th>State</th><th>How to see it</th></tr>
</thead>
<tbody>
<tr><td>ENG-EXT</td><td>2</td><td>Shown</td><td>GitHub, Discord, ntfy and Gmail were added as separate connector projects without changing the engine; each appears in <code>GET /about.json</code>. Connectors reference only <code>Area.Abstractions</code>, so the compiler forbids them to touch the engine.</td></tr>
<tr><td>SEC-CRYPTO</td><td>2</td><td>Shown</td><td>OAuth tokens are encrypted with AES-256-GCM before they reach the database; the key (<code>TOKEN_ENCRYPTION_KEY</code>) is never in the database and lives in <code>.env</code>, which Git ignores; <code>.env.example</code> ships a demo key that is public. Evidence note: <code>documentation/security/token-encryption-evidence.md</code>, next to the description in <code>token-encryption.md</code>.</td></tr>
<tr><td>SYS-HEALTH</td><td>1</td><td>Shown</td><td><code>GET /health</code> probes the database (a real query), the identity providers (does the token endpoint answer, 0.4-second budget, answer kept 30 seconds) and the hook scheduler (a pass finished in the last three ticks) side by side, each with its own status and duration, and answers in under one second: <code>docker compose stop db</code>, then <code>curl localhost:8080/health</code> answers <code>503</code> with <code>"database":&#123;"status":"down",...&#125;</code>. An unreachable identity provider is <code>degraded</code> and the answer stays <code>200</code>.</td></tr>
<tr><td>SEC-DEPS</td><td>1</td><td>Shown (web client)</td><td>The CI runs <code>npm audit --audit-level=high</code> on the web client and fails the pull request on a high vulnerability. The server and the mobile app have no scan of their own: the .NET SDK's restore audit fails a server build on a high-severity package, but it is not a configured control. Evidence note: <code>documentation/security/dependency-scan-evidence.md</code>.</td></tr>
<tr><td>ENG-ADR</td><td>1</td><td>Shown</td><td>The three decision records (connectors, workflow storage, engine) are Accepted.</td></tr>
<tr><td>ENG-RETRY</td><td>2</td><td>Done on the server</td><td>Transient failures of the poll and of every reaction are retried with growing delays (configuration <code>Engine:Retry</code>), then the run ends in <code>dead_letter</code>; each event key runs once. A retry resumes at the failed step and never runs a step that succeeded again. A dead letter (or a failed run) is listed, read with its failed step and replayed through the API, and the replay runs each reaction at most once.</td></tr>
<tr><td>SEC-AUTH</td><td>2</td><td>In progress (server)</td><td>The login with an external provider goes through the same PKCE and state checks as the service connection. The six sign-in endpoints are limited to 10 requests per minute per client address and per endpoint, the confirmation resend included because it sends a mail on every call (over the limit: <code>429</code> with <code>Retry-After</code> and <code>"code": "rate_limited"</code>), and the page the callback returns to comes from the server's configuration only: <code>Area:Web:LoginCallbackUrl</code>, plus <code>Area:Web:LoginCallbackUrls</code>, every entry checked at start. A sign-in started with <code>?client=mobile</code> gets its own configured address, so the app has one to ask for; its login screen still takes an email and a password only. Evidence note: <code>documentation/security/sign-in-evidence.md</code>.</td></tr>
</tbody>
</table>
<p>Shown at the Defense 2: <strong>7 points out of 11</strong> (ENG-EXT, SEC-CRYPTO, SYS-HEALTH, SEC-DEPS, ENG-ADR), above the third required.</p>
<h2 id="acceptance-criteria">Acceptance criteria and where to observe them</h2>
<p>One table per selected feature. The subject is not in this repository, so each criterion is worded from the Goal column above, the architecture page, the decision records and the evidence notes; the subject's own wording wins if they differ. The state is the one observed on this branch and does not change the status above.</p>
<p>Test names are <code>Class.Method</code> in <code>src/server/tests/</code>. Build once with <code>dotnet build src/server/Area.sln -c Release</code>, then run one test with <code>dotnet test src/server/Area.sln -c Release --no-build --filter "FullyQualifiedName~Class.Method"</code>. The tests marked Docker start a PostgreSQL container, so Docker must be running. Commands starting with <code>grep</code> or <code>npm</code> run from the repository root unless a <code>cd</code> says otherwise.</p>
<h3 id="criteria-eng-ext">ENG-EXT</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>A common, documented interface covers validation and execution for every node</td><td><code>NodeBaseTests.Valid_parameters_have_no_error</code>, <code>NodeBaseTests.Execute_with_invalid_parameters_is_a_permanent_failure</code>. The contracts are in <code>src/server/src/Area.Abstractions</code>.</td><td>Observed.</td></tr>
<tr><td>Nodes are registered at startup, with no dynamic loading</td><td><code>NodeRegistryTests.Finds_a_registered_node</code>, <code>NodeRegistryTests.Rejects_two_nodes_with_the_same_type</code>, <code>GitHubRegistrationTests.The_service_the_trigger_and_the_reaction_are_registered</code>, <code>DiscordRegistrationTests.The_service_and_the_reaction_are_registered</code>.</td><td>Observed. No test forbids dynamic loading; the code has none.</td></tr>
<tr><td>A connector is added without touching the engine</td><td><code>grep -H ProjectReference src/server/src/Area.Connectors.*/*.csproj</code> prints <code>Area.Abstractions</code> and nothing else for Timer, GitHub, Discord, ntfy and Gmail.</td><td>Observed. The compiler is the guard; no test checks what a connector commit touches.</td></tr>
<tr><td>The node appears in <code>about.json</code>, with no second hand-written catalogue</td><td><code>ApiTests.About_json_lists_the_timer_service</code>, <code>ApiTests.Every_node_has_a_description_a_params_schema_and_outputs</code>. Live: start the server, then <code>curl localhost:8080/about.json</code> lists timer, github, discord, ntfy and gmail.</td><td>Observed.</td></tr>
</tbody>
</table>

<h3 id="criteria-eng-retry">ENG-RETRY</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>A transient failure is retried with growing delays</td><td><code>RunWorkerTests.A_retryable_failure_waits_the_backoff_and_the_wait_grows_by_the_configured_factor</code>, <code>RunWorkerTests.A_service_that_names_a_longer_wait_than_our_backoff_is_obeyed</code>.</td><td>Observed for the poll and for reactions: <code>RunStatusTests.A_transient_reaction_failure_waits_for_a_retry_with_the_configured_delay</code>, <code>RunStatusTests.A_transient_failure_on_the_last_attempt_dead_letters_the_run</code>. A permanent reaction error ends the run <code>failed</code> at once (<code>RunStatusTests.A_run_whose_reaction_fails_permanently_ends_failed_with_the_error_code_of_that_step</code>).</td></tr>
<tr><td>Retries are bounded, then the run goes to a dead letter store</td><td><code>RunWorkerTests.The_last_attempt_of_a_retryable_failure_goes_to_the_dead_letters</code>, <code>RunWorkerTests.A_permanent_failure_goes_to_the_dead_letters_on_its_first_attempt</code>, <code>RunQueueDatabaseTests.A_dead_lettered_run_is_kept_for_the_history_and_never_taken_again</code> (the last one needs Docker).</td><td>Observed. A dead-lettered run is reported with the status <code>dead_letter</code> (<code>AreaLastRunTests.Every_run_status_is_reported_as_it_is_stored</code>, needs Docker); no screen lists dead letters apart from the history.</td></tr>
<tr><td>Retries do not need a message broker</td><td><code>grep -n "image:" docker-compose.yml</code> prints one line, <code>postgres:19</code>. PostgreSQL is the queue: <code>RunQueueDatabaseTests.Two_workers_reading_the_same_queue_take_different_runs</code>, <code>RunQueueDatabaseTests.A_run_handed_to_a_worker_that_never_settles_it_is_queued_again_unchanged</code> (Docker).</td><td>Observed.</td></tr>
<tr><td>The same event never runs twice</td><td><code>DatabaseTests.The_same_event_can_never_be_recorded_twice</code>, <code>RunQueueDatabaseTests.The_same_event_seen_twice_stays_one_row_and_is_new_only_the_first_time</code>, <code>SchedulerDatabaseTests.Two_schedulers_running_at_the_same_time_queue_each_due_area_once</code> (Docker).</td><td>Observed.</td></tr>
<tr><td>A retry does not run a reaction twice</td><td>Every reaction receives its idempotency key: <code>SendNotificationTests.The_idempotency_key_becomes_the_sequence_id_that_ntfy_accepts</code>.</td><td>Observed. A retry skips every step that succeeded and reuses its recorded output (<code>RunStatusTests.A_retry_skips_the_steps_that_succeeded_and_reuses_the_recorded_event</code>, <code>RunQueueDatabaseTests.A_run_whose_reaction_waits_for_a_retry_resumes_with_the_recorded_event_and_skips_what_succeeded</code>, needs Docker); the step that failed gets the same key <code>&#123;runId&#125;:&#123;nodeId&#125;</code>, which ntfy uses as its sequence id.</td></tr>
<tr><td>A failed run can be replayed</td><td><code>POST /areas/&#123;id&#125;/runs/&#123;runId&#125;/replay</code> on a <code>dead_letter</code> or <code>failed</code> run (<code>RunHistoryTests</code>, needs Docker).</td><td>Observed through the API.</td></tr>
</tbody>
</table>

<h3 id="criteria-sec-crypto">SEC-CRYPTO</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>OAuth tokens are stored encrypted, never in clear</td><td><code>TokenProtectorTests.A_token_survives_the_round_trip</code>, <code>TokenProtectorTests.The_same_token_never_gives_the_same_blob</code>, <code>TokenEncryptionDatabaseTests.The_token_columns_hold_ciphertext_only</code>, <code>ConnectionCallbackTests.A_good_callback_stores_the_account_with_encrypted_tokens</code> (the last two need Docker; <code>TokenEncryptionDatabaseTests</code> reads the raw column).</td><td>Observed.</td></tr>
<tr><td>A tampered blob is refused</td><td><code>TokenProtectorTests.Every_flipped_byte_is_refused</code>, <code>TokenProtectorTests.A_truncated_blob_or_one_from_another_key_is_refused</code>.</td><td>Observed. The scope is the content of the blob: one altered byte, a truncated blob and a blob written by another key are all refused. A whole blob copied from another row is <strong>not</strong> refused, because only the version byte is authenticated, not the user, the service or the row.</td></tr>
<tr><td>The key is outside the repository and the database, and the server refuses to start without it</td><td><code>TokenProtectorTests.A_missing_or_malformed_key_says_what_to_fix</code>, <code>TokenProtectorTests.The_server_does_not_start_with_a_database_and_no_key</code>. The key is <code>TOKEN_ENCRYPTION_KEY</code> in <code>.env</code>, which Git ignores.</td><td>Observed, with one limit: <code>.env.example</code> ships a demo key that is published in Git. On a machine others can reach, replace it with <code>openssl rand -base64 32</code>.</td></tr>
<tr><td>An evidence note: attack, reproduction, protection, result, limits</td><td>Open <code>documentation/security/token-encryption-evidence.md</code>.</td><td>Yes: claim, attack scenarios, reproduction, evidence, protection, verification and limits. Its table says, for each of the six criteria of the ticket, whether it was measured live, shown by a test or only read in the code. On 2026-12-20 no API was running and no row was stored, so the database, log and altered-byte criteria rest on tests, not on a live stack.</td></tr>
</tbody>
</table>

<h3 id="criteria-sys-health">SYS-HEALTH</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td><code>/health</code> reports the state of each dependency</td><td><code>HealthTests.Health_is_healthy_and_reports_every_dependency_as_not_configured</code>, <code>HealthDatabaseTests.Health_is_healthy_and_reports_the_database_as_up_when_it_answers</code> (the second needs Docker). Live: <code>curl localhost:8080/health</code> answers <code>200</code> and lists <code>database</code>, <code>oidc</code> and <code>scheduler</code>.</td><td>Observed for the database. <code>oidc</code> and <code>scheduler</code> always report <code>not_configured</code>.</td></tr>
<tr><td>When a dependency is down, <code>/health</code> says which one and answers <code>503</code></td><td><code>HealthTests.Health_answers_service_unavailable_and_reports_the_database_as_down_when_it_cannot_be_reached</code>, <code>HealthTests.Health_answers_service_unavailable_when_a_dependency_is_down</code>. The live reproduction, with <code>docker compose stop db</code>, is in the status table above.</td><td>Observed. The database probe gives up after 2 seconds (<code>src/server/src/Area.Api/Health/DatabaseHealthCheck.cs</code>); no test makes it hang.</td></tr>
</tbody>
</table>

<h3 id="criteria-sec-auth">SEC-AUTH</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>The login uses PKCE</td><td><code>OidcLoginTests.Start_asks_for_openid_with_pkce_and_comes_back_to_the_login_callback</code>, <code>ConnectionStartTests.Start_builds_the_provider_url_with_a_pkce_s256_challenge</code> (both need Docker). Screen: the login page of the web client shows a &#8220;Continue with Google&#8221; button once <code>GOOGLE_OAUTH_CLIENT_ID</code> is set.</td><td>Observed on the server by tests, for the login and for the service connection. The screen was not opened for this page.</td></tr>
<tr><td>A replayed or unsolicited callback is refused</td><td><code>OidcLoginTests.A_replayed_state_is_refused</code>, <code>ConnectionCallbackTests.A_state_works_once_and_a_replay_is_refused</code>, <code>ConnectionCallbackTests.An_unknown_state_is_refused_and_the_provider_is_never_called</code> (Docker).</td><td>Observed.</td></tr>
<tr><td>Login attempts are rate limited</td><td><code>AuthRateLimitTests</code> (needs Docker), or the <code>curl</code> loop of the evidence note. Screen: a twelfth wrong password on the login page answers that there were too many attempts.</td><td>Observed on the server: 10 requests per minute per address on each of the five sign-in endpoints, <code>429</code> with <code>Retry-After</code> and <code>"code": "rate_limited"</code>. Per address, not per account; the routes behind a token are not limited.</td></tr>
<tr><td>Redirects follow an allow list</td><td><code>LoginCallbackAllowListTests</code> and <code>LoginCallbackRedirectTests</code> (the second needs Docker), plus <code>MobileLoginCallbackTests</code> and <code>MobileLoginRedirectTests</code> for the app's address (the second needs Docker).</td><td>Observed on the server: the return page is <code>Area:Web:LoginCallbackUrl</code>, <code>Area:Web:LoginCallbackUrls</code> adds more, every entry is checked when the server starts, and a return address carried by the request is ignored. A sign-in started with <code>?client=mobile</code> ends at the app address <code>Area:Mobile:LoginCallbackUrl</code>, checked at start like a web entry; a request names a client, never an address.</td></tr>
<tr><td>The same login is available on mobile</td><td>Nothing to run: the mobile login screen takes an email and a password only (<code>src/mobile/DOC.md</code>, &#8220;Next sprints&#8221;).</td><td>Not done.</td></tr>
<tr><td>An evidence note: attack, reproduction, protection, result, limits</td><td><code>documentation/security/sign-in-evidence.md</code>.</td><td>Written for the server half, the app's return address included. How the phone opens the provider page and stores its token is not in it.</td></tr>
</tbody>
</table>

<h3 id="criteria-sec-deps">SEC-DEPS</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>A vulnerable dependency fails the CI job</td><td>Pull request, Checks, job <code>web</code>, step &#8220;Audit dependencies&#8221; (<code>.github/workflows/ci.yml</code>). Locally: <code>cd src/web-client &amp;&amp; npm audit --audit-level=high</code> prints <code>found 0 vulnerabilities</code> today.</td><td>Observed for the web client. Whether a failing job blocks the merge depends on the branch protection of the repository, which this page does not show.</td></tr>
<tr><td>The server and mobile dependencies are covered too</td><td>Nothing to run: the <code>server</code> and <code>mobile</code> jobs of <code>.github/workflows/ci.yml</code> have no audit step.</td><td>Not done.</td></tr>
</tbody>
</table>

<h3 id="criteria-eng-adr">ENG-ADR</h3>
<table>
<thead>
<tr><th>Criterion</th><th>Where to observe it</th><th>State</th></tr>
</thead>
<tbody>
<tr><td>Three records exist, one of them on the workflow engine</td><td>Open <a href="/developer/decisions">Decision records</a>, or run <code>grep -H "Status:" documentation/AREA/src/routes/developer/adr-*/+page.svelte</code>: three files, the engine one included.</td><td>Observed.</td></tr>
<tr><td>Each record has a status and a date</td><td><code>grep -H "Status:\|Date:" documentation/AREA/src/routes/developer/adr-*/+page.svelte</code> prints six lines: Accepted, 2026-12-01.</td><td>Observed.</td></tr>
<tr><td>Each says why it deserved a record, which real alternatives were compared, the accepted consequences, and what the product would look like under the rejected options</td><td><code>grep -c 'id="why-this-decision-matters"\|id="considered-options"\|id="consequences"\|id="what-the-product' documentation/AREA/src/routes/developer/adr-*/+page.svelte</code> prints <code>4</code> for each of the three files.</td><td>Observed: the four sections exist. The command does not judge their content.</td></tr>
</tbody>
</table>
<h2 id="watch-out">Watch out</h2>
<ul>
<li>Each SEC feature needs an evidence note: attack, reproduction, protection, result, limits.</li>
<li>ENG-RETRY: plan how to avoid duplicate effects in the engine from week 2.</li>
<li>SEC-AUTH: must be tested on the mobile login early.</li>
</ul>
</article>

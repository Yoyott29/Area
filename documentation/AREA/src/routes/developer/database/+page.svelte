<svelte:head>
  <title>Database model - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="database-model">Database model</h1>
<p><strong>Status: implemented.</strong> The ten tables below are the database the server runs against: the model is declared in <code>src/server/src/Area.Infrastructure/AreaDb.cs</code>, the schema arrives through EF Core migrations (<code>20261206145559_InitialCreate</code>, then <code>20261213123120_RunStatusFailed</code>, both under <code>src/server/src/Area.Infrastructure/Migrations</code>), and <code>docker compose up</code> applies them to the <code>db</code> container on start. This page describes the schema as it is, column for column, and <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/db/schema.sql"
>explorations/db/schema.sql</a> is kept as a plain-SQL reading of the same ten tables.</p>
<p>Why PostgreSQL: see <a href="/developer/persistence">tech/persistence.md</a>. How the engine uses these tables: see <a
  href="/developer/architecture#7-hooks-and-engine-execution-model"
>area.md section 7</a>.</p>
<h2 id="the-model-at-a-glance">The model at a glance</h2>
<p>Four groups of tables:</p>
<table>
<thead>
<tr>
<th>Group</th>
<th>Tables</th>
<th>Question it answers</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Accounts</strong></td>
<td><code>users</code>, <code>user_identities</code>, <code>email_confirmations</code>, <code>refresh_tokens</code></td>
<td>Who is the user, and how do they log in?</td>
</tr>
<tr>
<td><strong>Connected services</strong></td>
<td><code>user_services</code>, <code>oauth_states</code></td>
<td>Which GitHub / Gmail / Discord accounts did they connect?</td>
</tr>
<tr>
<td><strong>AREAs</strong></td>
<td><code>areas</code></td>
<td>Which automations did they create?</td>
</tr>
<tr>
<td><strong>Execution</strong></td>
<td><code>seen_events</code>, <code>runs</code>, <code>run_steps</code></td>
<td>What happened, and did it work?</td>
</tr>
</tbody>
</table>
<pre class="language-mermaid">{@html `<code class="language-mermaid">erDiagram
    users ||--o&#123; user_identities : &quot;logs in with Google&quot;
    users ||--o&#123; email_confirmations : &quot;confirms email&quot;
    users ||--o&#123; refresh_tokens : &quot;has sessions&quot;
    users ||--o&#123; oauth_states : &quot;is connecting&quot;
    users ||--o&#123; user_services : &quot;connects&quot;
    users ||--o&#123; areas : &quot;creates&quot;
    areas ||--o&#123; seen_events : &quot;has already seen&quot;
    areas ||--o&#123; runs : &quot;is executed as&quot;
    runs ||--o&#123; run_steps : &quot;is made of&quot;

    users &#123;
        uuid id PK
        text email UK &quot;users_email_key&quot;
        text password_hash &quot;null when the account came from a provider&quot;
        timestamptz email_confirmed_at
        text locale &quot;en or fr&quot;
        timestamptz created_at
    &#125;
    user_identities &#123;
        uuid id PK
        uuid user_id FK
        text provider &quot;google&quot;
        text subject &quot;Google user id&quot;
    &#125;
    email_confirmations &#123;
        text token_hash PK &quot;the link, hashed, never the clear token&quot;
        uuid user_id FK
        timestamptz expires_at
        timestamptz used_at &quot;set on the first click: one link, one confirmation&quot;
    &#125;
    refresh_tokens &#123;
        uuid id PK
        uuid user_id FK
        text token_hash UK &quot;refresh_tokens_token_hash_key: the clear token is never stored&quot;
        timestamptz expires_at
        timestamptz revoked_at &quot;logout sets it, the row stays for the audit&quot;
        timestamptz created_at
    &#125;
    oauth_states &#123;
        text state PK &quot;random, deleted as soon as the callback consumes it&quot;
        uuid user_id FK
        text service_id
        text code_verifier &quot;PKCE secret kept on our side&quot;
        text redirect_uri &quot;the address we sent, replayed on the callback&quot;
        timestamptz expires_at &quot;single use: the callback deletes it, expired ones are swept as new authorizations start&quot;
    &#125;
    user_services &#123;
        uuid id PK
        uuid user_id FK
        text service_id &quot;github, gmail, discord&quot;
        text external_account &quot;login or email&quot;
        bytea access_token_enc &quot;AES-256-GCM blob, never clear&quot;
        bytea refresh_token_enc &quot;AES-256-GCM blob, nullable&quot;
        timestamptz expires_at &quot;when the access token dies: what tells the refresher to act&quot;
        text scopes &quot;what the user actually agreed to&quot;
        text status &quot;active, needs_reconnect&quot;
        int key_version &quot;which key encrypted the blobs, see SEC-CRYPTO&quot;
        timestamptz created_at
    &#125;
    areas &#123;
        uuid id PK
        uuid user_id FK
        text name
        bool enabled
        jsonb definition &quot;the whole workflow, one document&quot;
        int definition_version &quot;defaults to 1&quot;
        text trigger_type &quot;copied from definition, indexed&quot;
        int poll_interval_seconds &quot;how often this AREA polls its trigger&quot;
        timestamptz next_poll_at &quot;when to check again, indexed&quot;
        jsonb trigger_state &quot;where the last check stopped&quot;
        timestamptz created_at
        timestamptz updated_at
    &#125;
    seen_events &#123;
        uuid area_id PK
        text event_key PK &quot;github:issue:repo#42: the pair is the primary key&quot;
        timestamptz seen_at
    &#125;
    runs &#123;
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb trigger_output &quot;event data: title, author, labels, url&quot;
        jsonb definition_snapshot &quot;the workflow as it was when the event arrived&quot;
        text status &quot;queued, running, waiting_retry, succeeded, failed, dead_letter&quot;
        text branch &quot;then or else, null without a condition&quot;
        timestamptz next_attempt_at &quot;set while a retry is pending, indexed with status&quot;
        text error_code &quot;the failing step's code&quot;
        timestamptz created_at
        timestamptz finished_at
    &#125;
    run_steps &#123;
        uuid id PK
        uuid run_id FK
        text node_id &quot;alert_discord&quot;
        text node_type &quot;discord.send_webhook_message&quot;
        text status &quot;running, succeeded, failed, unknown&quot;
        int attempts
        text idempotency_key UK &quot;run id : node id, handed to the provider&quot;
        jsonb input &quot;the parameters the node received&quot;
        jsonb output
        text error_code
        text error_message
        timestamptz started_at
        timestamptz finished_at
    &#125;</code>`}</pre>
<h2 id="each-table-in-plain-words">Each table in plain words</h2>
<table>
<thead>
<tr>
<th>Table</th>
<th>One row =</th>
<th>Example</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>users</code></td>
<td>one person with an AREA account</td>
<td><code>arthur@example.com</code>, locale <code>fr</code></td>
</tr>
<tr>
<td><code>user_identities</code></td>
<td>a Google account the user logs in with</td>
<td>provider <code>google</code>, subject <code>10945…</code></td>
</tr>
<tr>
<td><code>email_confirmations</code></td>
<td>a pending “confirm your email” link</td>
<td>expires in 24 h</td>
</tr>
<tr>
<td><code>refresh_tokens</code></td>
<td>a logged-in session on the web or the phone</td>
<td>revoked on logout</td>
</tr>
<tr>
<td><code>oauth_states</code></td>
<td>a “Connect GitHub” click waiting for GitHub’s answer</td>
<td>deleted after the callback or after 10 min</td>
</tr>
<tr>
<td><code>user_services</code></td>
<td>a connected third-party account, tokens encrypted</td>
<td>Arthur’s GitHub account <code>arthur-p</code></td>
</tr>
<tr>
<td><code>areas</code></td>
<td>one automation</td>
<td>“Bug triage”: new issue → Discord (+ Gmail if bug)</td>
</tr>
<tr>
<td><code>seen_events</code></td>
<td>an event an AREA has already handled</td>
<td>issue <code>#42</code> of <code>area-team/area</code></td>
</tr>
<tr>
<td><code>runs</code></td>
<td>one execution of an AREA for one event</td>
<td>issue #42 → branch <code>then</code> → <code>succeeded</code></td>
</tr>
<tr>
<td><code>run_steps</code></td>
<td>one reaction inside a run</td>
<td><code>alert_discord</code> succeeded after 1 attempt</td>
</tr>
</tbody>
</table>
<h2
  id="following-one-area-through-the-tables"
>Following one AREA through the tables</h2>
<p>The MVP example: <em>new GitHub issue → a message on Discord, plus an ntfy push when the title contains “urgent”. The Gmail mail was in the first plan and moved after the defence, so the demo needs no OAuth2 connection.</em></p>
<ol>
<li>
<p><strong>Arthur signs up.</strong> One row in <code>users</code>, one in <code>email_confirmations</code>. He clicks the link: <code>email_confirmed_at</code> is set.</p>
</li>
<li>
<p><strong>He connects GitHub.</strong> One row in <code>oauth_states</code> (random <code>state</code> + PKCE secret). GitHub calls us back, we check the <code>state</code>, then save one row in <code>user_services</code> with the token <strong>encrypted</strong>. Gmail works the same way. <strong>Discord does not</strong>: it is registered as <code>AuthKind.WebhookUrl</code>, so its webhook address is a parameter of the reaction inside <code>definition</code> and no <code>user_services</code> row is written for it.</p>
</li>
<li>
<p><strong>He creates the AREA in the web builder.</strong> One row in <code>areas</code>. The whole workflow is in the <code>definition</code> column, as JSON (<a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/mvp-bug-triage.json"
>full example</a>, whose node names predate the renames; the names below are the ones the server accepts today):</p>
<pre class="language-json">{@html `<code class="language-json"><span class="token punctuation">&#123;</span>
  <span class="token property">"trigger"</span><span class="token operator">:</span>   <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"github.new_issue"</span><span class="token punctuation">,</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"repository"</span><span class="token operator">:</span> <span class="token string">"area-team/area"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"condition"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"left"</span><span class="token operator">:</span> <span class="token string">"&#123;&#123;trigger.labels&#125;&#125;"</span><span class="token punctuation">,</span> <span class="token property">"operator"</span><span class="token operator">:</span> <span class="token string">"contains"</span><span class="token punctuation">,</span> <span class="token property">"right"</span><span class="token operator">:</span> <span class="token string">"bug"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"then"</span><span class="token operator">:</span> <span class="token punctuation">[</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_webhook_message"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"gmail.send_email"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">]</span><span class="token punctuation">,</span>
  <span class="token property">"else"</span><span class="token operator">:</span> <span class="token punctuation">[</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_webhook_message"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">]</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p><code>trigger_type</code> (<code>github.new_issue</code>) and <code>next_poll_at</code> are copied into real columns so the scheduler can find due AREAs with an index, without reading the JSON.</p>
</li>
<li>
<p><strong>Every few seconds, the engine asks:</strong> <code>SELECT … FROM areas WHERE enabled AND next_poll_at &lt;= now()</code>. Our AREA is due: the engine asks GitHub for new issues since <code>trigger_state</code> (the last issue number seen).</p>
</li>
<li>
<p><strong>Issue #42 is new.</strong> In <strong>one transaction</strong>: insert <code>seen_events (area, 'github:issue:area-team/area#42')</code> and a row in <code>runs</code> with the issue data in <code>trigger_output</code>. If another worker already inserted that event, the primary key refuses the insert and nothing runs twice.</p>
</li>
<li>
<p><strong>The run executes.</strong> The condition is true (label <code>bug</code>), so <code>branch = 'then'</code>. One row in <code>run_steps</code> per reaction: <code>alert_discord</code> and <code>mail_lead</code>, each with its <code>attempts</code>, <code>input</code> and <code>output</code>.</p>
</li>
<li>
<p><strong>Gmail fails once</strong> (timeout): the run goes to <code>waiting_retry</code>, the step is retried. It works: the run becomes <code>succeeded</code>. After 4 failures it would be <code>dead_letter</code> and could be replayed by hand.</p>
</li>
<li>
<p><strong>The web and mobile clients</strong> read <code>runs</code> and <code>run_steps</code> to show the history: “issue #42 · then · 2/2 reactions OK”.</p>
</li>
</ol>
<h2 id="what-each-status-means">What each status means</h2>
<p>The words are not decoration: they carry the difference between “nothing happened” and “something may have happened”, which is what decides whether the engine is allowed to retry.</p>
<table>
<thead>
<tr>
<th>Column</th>
<th>Values</th>
<th>What each one commits us to</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>runs.status</code> (<code>runs_status_check</code>)</td>
<td><code>queued</code>, <code>running</code>, <code>waiting_retry</code>, <code>succeeded</code>, <code>failed</code>, <code>dead_letter</code></td>
<td><code>succeeded</code> means every step that ran succeeded. <code>failed</code> means the poll worked but a reaction step failed, and <code>error_code</code> is that step's. <code>dead_letter</code> is a poll that could not be completed at all. <code>failed</code> was added by the <code>RunStatusFailed</code> migration of 13 December: before it, a failed reaction had nowhere to land.</td>
</tr>
<tr>
<td><code>runs.branch</code> (<code>runs_branch_check</code>)</td>
<td><code>then</code> or <code>else</code>, or null</td>
<td>Which side of the condition ran. Null when the AREA has no condition, so the history can tell “no condition” from “the false branch”.</td>
</tr>
<tr>
<td><code>run_steps.status</code> (<code>run_steps_status_check</code>)</td>
<td><code>running</code>, <code>succeeded</code>, <code>failed</code>, <code>unknown</code></td>
<td><code>unknown</code> is the interesting one: the request left and we lost the answer, so the effect may or may not have happened, and the engine must not blindly repeat it.</td>
</tr>
<tr>
<td><code>user_services.status</code> (<code>user_services_status_check</code>)</td>
<td><code>active</code> or <code>needs_reconnect</code></td>
<td><code>needs_reconnect</code> is what a refused refresh leaves behind: the row keeps its encrypted blobs so the UI can name the account, and only the consent is missing.</td>
</tr>
</tbody>
</table>
<h2 id="keys-and-indexes-the-database-enforces">Keys and indexes the database enforces</h2>
<p>These are the names in the live schema, not a wish list. Each one is a rule the application does not have to get right on its own.</p>
<table>
<thead>
<tr>
<th>Name</th>
<th>On</th>
<th>The rule it holds</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>users_email_key</code></td>
<td><code>users (email)</code></td>
<td>One account per address; a second signup races and loses instead of making two users.</td>
</tr>
<tr>
<td><code>user_identities_provider_subject_key</code></td>
<td><code>user_identities (provider, subject)</code></td>
<td>The same provider account logs in to the same user, however many times the browser comes back.</td>
</tr>
<tr>
<td><code>refresh_tokens_token_hash_key</code></td>
<td><code>refresh_tokens (token_hash)</code></td>
<td>A session token addresses exactly one row, and the clear token is never in the table.</td>
</tr>
<tr>
<td><code>user_services_user_id_service_id_external_account_key</code></td>
<td><code>user_services (user_id, service_id, external_account)</code></td>
<td>Connecting the same account twice updates instead of duplicating; two different GitHub logins stay two rows.</td>
</tr>
<tr>
<td><code>run_steps_run_id_node_id_key</code></td>
<td><code>run_steps (run_id, node_id)</code></td>
<td>One row per node per run: a retry writes the same row, so the history stays readable.</td>
</tr>
<tr>
<td><code>run_steps_idempotency_key_key</code></td>
<td><code>run_steps (idempotency_key)</code></td>
<td>The key is <code>&lt;run id&gt;:&lt;node id&gt;</code>, built by the queue and handed to the connector, so a provider that supports it can refuse a second copy of the same reaction.</td>
</tr>
<tr>
<td><code>areas_due_idx</code> (partial, <code>WHERE enabled</code>)</td>
<td><code>areas (next_poll_at)</code></td>
<td>The poll query the engine runs every few seconds, <code>WHERE enabled AND next_poll_at &lt;= now()</code>, is an index scan. A disabled AREA is not in the index at all.</td>
</tr>
<tr>
<td><code>runs_todo_idx</code></td>
<td><code>runs (status, next_attempt_at)</code></td>
<td>Reading the next run to execute, in order, without sorting: that is the <code>FOR UPDATE SKIP LOCKED</code> query seen in the server log.</td>
</tr>
<tr>
<td><code>runs_history_idx</code></td>
<td><code>runs (area_id, created_at DESC)</code></td>
<td>The history screen reads the newest runs of one AREA straight off the index.</td>
</tr>
<tr>
<td><code>areas_user_idx</code>, <code>oauth_states_user_id_idx</code>, <code>email_confirmations_user_id_idx</code>, <code>refresh_tokens_user_id_idx</code>, <code>user_identities_user_id_idx</code></td>
<td>each table's <code>user_id</code></td>
<td>“Everything about this user” is an index lookup, and deleting a user walks the same indexes.</td>
</tr>
<tr>
<td><code>areas_poll_interval_seconds_check</code></td>
<td><code>areas (poll_interval_seconds)</code></td>
<td>The one-minute floor on polling is a database rule, so a hand-written or hand-edited row cannot poll a provider every few seconds and spend the API quota the whole stack shares.</td>
</tr>
<tr>
<td><code>users_locale_check</code></td>
<td><code>users (locale)</code></td>
<td>Only <code>en</code> and <code>fr</code> can be stored, which is what lets the clients pick a language without a fallback branch.</td>
</tr>
</tbody>
</table>
<p>On the encrypted columns: <a
  href="https://github.com/Yoyott29/Area/blob/dev/documentation/security/token-encryption.md"
>SEC-CRYPTO</a> documents the blob layout, the key rule and what rotation means. The short version is that <code>access_token_enc</code> and <code>refresh_token_enc</code> are AES-256-GCM blobs whose first byte is <code>key_version</code>, so a row always says which key made it unreadable to everybody else.</p>
<h2 id="why-this-shape">Why this shape</h2>
<table>
<thead>
<tr>
<th>Choice</th>
<th>Why</th>
<th>Rejected alternative</th>
</tr>
</thead>
<tbody>
<tr>
<td>Workflow in one <code>jsonb</code> column</td>
<td>A workflow is always loaded and saved as a whole, and each reaction has different parameters</td>
<td>One table per node and per parameter: many joins and rewrites on every save (<a
  href="/developer/adr-workflow-storage"
>decision 02</a>)</td>
</tr>
<tr>
<td>Some JSON fields copied into columns (<code>trigger_type</code>, <code>next_poll_at</code>)</td>
<td>The scheduler searches them all the time: they need an index</td>
<td>Searching inside the JSON on every poll</td>
</tr>
<tr>
<td><code>seen_events</code> primary key</td>
<td>The database itself guarantees an event fires once, even with two workers</td>
<td>Checking in C# before inserting: two workers can both pass the check</td>
</tr>
<tr>
<td><code>seen_events</code> separate from <code>runs</code></td>
<td>When an AREA is enabled, existing issues are marked “seen” without running; old runs can be deleted without forgetting what was seen</td>
<td>One table: enabling an AREA on a repo with 30 issues would fire 30 times</td>
</tr>
<tr>
<td><code>definition_snapshot</code> in <code>runs</code></td>
<td>Editing an AREA must not change a run waiting for a retry</td>
<td>Reading the current definition: a retry could run a different workflow</td>
</tr>
<tr>
<td>Tokens encrypted (<code>bytea</code>)</td>
<td>Tokens are our most sensitive data (SEC-CRYPTO); the key is outside the database</td>
<td>Plain text: a database dump gives access to every user’s GitHub and Gmail</td>
</tr>
<tr>
<td><code>uuid</code> ids</td>
<td>Ids appear in URLs and in the API: not guessable, generated anywhere</td>
<td><code>serial</code> ints: <code>/areas/1</code>, <code>/areas/2</code> invite guessing</td>
</tr>
</tbody>
</table>
<h2 id="settled-and-still-open">Settled, and still open</h2>
<p>Three of the four questions the proposal left are answered by the schema that now runs:</p>
<ul>
<li><strong>Discord: webhook or OAuth2?</strong> Webhook. The connector declares <code>AuthKind.WebhookUrl</code>, the address travels in the reaction's parameters, and nothing is stored in <code>user_services</code>. That is also why the MVP workflow needs no OAuth2 at all.</li>
<li><strong>Two accounts of the same service?</strong> Yes, and the unique key is what says so: <code>(user_id, service_id, external_account)</code> separates two GitHub logins and folds a reconnection of the same login onto one row.</li>
<li><strong>Key rotation.</strong> <code>key_version</code> is in the table and in the blob, so old rows stay readable once a second key exists. Loading more than one key from configuration is the part that is not wired yet.</li>
</ul>
<p>Still open, on purpose:</p>
<ol>
<li>How long do we keep <code>runs</code> and <code>seen_events</code>? (Proposal: runs 30 days, seen events as long as the AREA exists.) Nothing prunes them today: the only sweep in the code removes expired <code>oauth_states</code>.</li>
<li>Do we need an <code>audit_log</code> table for security evidence (logins, token use)?</li>
<li><code>definition_version</code> is declared and defaults to 1, but nothing bumps it yet. What protects a waiting retry today is <code>runs.definition_snapshot</code>, not the version: if the column is meant to drive something (cache keys, “this run used an older definition” in the UI), something has to write it.</li>
</ol>
</article>

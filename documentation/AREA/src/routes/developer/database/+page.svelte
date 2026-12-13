<svelte:head>
  <title>Database model - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="database-model-proposal">Database model (proposal)</h1>
<p><strong>Status: research proposal.</strong> This is the model we plan to use in PostgreSQL. It will be validated and turned into EF Core migrations in task S2. The SQL version is in <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/db/schema.sql"
>../../explorations/db/schema.sql</a> and runs on PostgreSQL 19 as is.</p>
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
        text email UK
        text password_hash &quot;null if Google only&quot;
        timestamptz email_confirmed_at
        text locale &quot;en or fr&quot;
    &#125;
    user_identities &#123;
        uuid id PK
        uuid user_id FK
        text provider &quot;google&quot;
        text subject &quot;Google user id&quot;
    &#125;
    email_confirmations &#123;
        text token_hash PK
        uuid user_id FK
        timestamptz expires_at
    &#125;
    refresh_tokens &#123;
        uuid id PK
        uuid user_id FK
        text token_hash UK
        timestamptz expires_at
    &#125;
    oauth_states &#123;
        text state PK
        uuid user_id FK
        text service_id
        text code_verifier &quot;PKCE&quot;
    &#125;
    user_services &#123;
        uuid id PK
        uuid user_id FK
        text service_id &quot;github, gmail, discord&quot;
        text external_account &quot;login or email&quot;
        bytea access_token_enc &quot;encrypted&quot;
        bytea refresh_token_enc &quot;encrypted&quot;
        text status &quot;active, needs_reconnect&quot;
    &#125;
    areas &#123;
        uuid id PK
        uuid user_id FK
        text name
        bool enabled
        jsonb definition &quot;the workflow&quot;
        text trigger_type &quot;copied from definition&quot;
        timestamptz next_poll_at &quot;when to check again&quot;
        jsonb trigger_state &quot;where the last check stopped&quot;
    &#125;
    seen_events &#123;
        uuid area_id PK
        text event_key PK &quot;github:issue:repo#42&quot;
    &#125;
    runs &#123;
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb trigger_output &quot;event data&quot;
        text status &quot;queued to succeeded, failed or dead_letter&quot;
        text branch &quot;then or else&quot;
    &#125;
    run_steps &#123;
        uuid id PK
        uuid run_id FK
        text node_id &quot;alert_discord&quot;
        text status
        int attempts
        jsonb output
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
<p>The MVP example: <em>new GitHub issue → if label “bug” → Discord message + Gmail mail, otherwise Discord only.</em></p>
<ol>
<li>
<p><strong>Arthur signs up.</strong> One row in <code>users</code>, one in <code>email_confirmations</code>. He clicks the link: <code>email_confirmed_at</code> is set.</p>
</li>
<li>
<p><strong>He connects GitHub.</strong> One row in <code>oauth_states</code> (random <code>state</code> + PKCE secret). GitHub calls us back, we check the <code>state</code>, then save one row in <code>user_services</code> with the token <strong>encrypted</strong>. Same for Gmail and Discord.</p>
</li>
<li>
<p><strong>He creates the AREA in the web builder.</strong> One row in <code>areas</code>. The whole workflow is in the <code>definition</code> column, as JSON (<a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/mvp-bug-triage.json"
>full example</a>):</p>
<pre class="language-json">{@html `<code class="language-json"><span class="token punctuation">&#123;</span>
  <span class="token property">"trigger"</span><span class="token operator">:</span>   <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"github.issue_opened"</span><span class="token punctuation">,</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"repository"</span><span class="token operator">:</span> <span class="token string">"area-team/area"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"condition"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"left"</span><span class="token operator">:</span> <span class="token string">"&#123;&#123;trigger.labels&#125;&#125;"</span><span class="token punctuation">,</span> <span class="token property">"operator"</span><span class="token operator">:</span> <span class="token string">"contains"</span><span class="token punctuation">,</span> <span class="token property">"right"</span><span class="token operator">:</span> <span class="token string">"bug"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"then"</span><span class="token operator">:</span> <span class="token punctuation">[</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_message"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"gmail.send_mail"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">]</span><span class="token punctuation">,</span>
  <span class="token property">"else"</span><span class="token operator">:</span> <span class="token punctuation">[</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_message"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">]</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p><code>trigger_type</code> (<code>github.issue_opened</code>) and <code>next_poll_at</code> are copied into real columns so the scheduler can find due AREAs with an index, without reading the JSON.</p>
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
<h2 id="open-questions-to-settle-in-s2">Open questions (to settle in S2)</h2>
<ol>
<li>How long do we keep <code>runs</code> and <code>seen_events</code>? (Proposal: runs 30 days, seen events as long as the AREA exists.)</li>
<li>Discord: webhook URL stored in <code>user_services</code> (proposal) or OAuth2?</li>
<li>Can a user connect two accounts of the same service (two GitHub accounts)? The <code>UNIQUE (user_id, service_id, external_account)</code> already allows it.</li>
<li>Do we need an <code>audit_log</code> table for security evidence (logins, token use)?</li>
</ol>
</article>

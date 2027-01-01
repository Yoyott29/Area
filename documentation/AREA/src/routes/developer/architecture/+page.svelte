<svelte:head>
  <title>Architecture - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="area-architecture-how-areas-work">AREA architecture: how AREAs work</h1>
<p>Status: <strong>proposal for the team</strong> (2026-12-01). Answers the jury’s questions from the Plan defense:
<em>“How do the AREAs work?”</em>, <em>“What will the architecture be? JSON?”</em>, <em>“Config files or something else? Compare solutions.”</em></p>
<p>Stack (decided): ASP.NET Core 10 minimal API (C#), PostgreSQL, Svelte 5 web client, Flutter Android client, Docker Compose.</p>
<p>Companion files:</p>
<ul>
<li><a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/mvp-bug-triage.json"
><code>explorations/area-format/mvp-bug-triage.json</code></a>: the bug-triage workflow designed at the Plan milestone.</li>
<li><a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/final-bug-triage-4-reactions.json"
><code>explorations/area-format/final-bug-triage-4-reactions.json</code></a>: a workflow with 4 reaction nodes on one path (final defense requirement).<br>
These two files predate the node renames (<code>github.issue_opened</code> became <code>github.new_issue</code>, <code>discord.send_message</code> became <code>discord.send_webhook_message</code>) and are kept as they are because the engine tests load them as fixtures. The current node names are the ones in <code>GET /about.json</code> and in the examples of this page.</li>
<li><a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/workflow.schema.json"
><code>explorations/area-format/workflow.schema.json</code></a>: JSON Schema of a workflow definition (both examples validate against it).</li>
<li><a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/about.json"
><code>explorations/area-format/about.json</code></a>: catalogue generated from the node registry.</li>
<li>Architecture Decision Records (ADRs): <a href="/developer/decisions">decision records</a> (<a href="/developer/adr-connectors">connectors</a>, <a href="/developer/adr-workflow-storage">workflow storage</a>, <a href="/developer/adr-engine">engine</a>).</li>
</ul>
<hr>
<h2 id="contents">Contents</h2>
<ol>
<li><a href="#1-vocabulary">Vocabulary</a></li>
<li><a href="#2-how-an-area-works-end-to-end">How an AREA works end to end</a></li>
<li><a href="#3-global-architecture">Global architecture</a></li>
<li><a
  href="#4-how-services-actions-and-reactions-are-defined"
>How services, actions and reactions are defined: 4 solutions compared</a></li>
<li><a href="#5-how-a-users-area-is-stored">How a user’s AREA is stored</a></li>
<li><a href="#6-data-model">Data model</a></li>
<li><a href="#7-hooks-and-engine-execution-model">Hooks and engine execution model</a></li>
<li><a href="#8-aboutjson">about.json</a></li>
<li><a
  href="#9-adding-a-new-service-step-by-step"
>Adding a new service, step by step</a></li>
<li><a href="#10-api-surface">API surface</a></li>
<li><a
  href="#11-mvp-vs-final-and-the-next-defense-demo"
>MVP vs final, and the next defense demo</a></li>
<li><a href="#12-open-questions">Open questions</a></li>
</ol>
<hr>
<h2 id="1-vocabulary">1. Vocabulary</h2>
<p>Words in <strong>bold</strong> are the project’s fixed vocabulary. We use them everywhere: code, API, UI, docs.</p>
<table>
<thead>
<tr>
<th>Term</th>
<th>Meaning in our product</th>
<th>In code</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Service</strong></td>
<td>A third-party platform the user holds an account on (GitHub, Discord) or one that needs no account (Timer, ntfy). Offers actions and/or reactions.</td>
<td><code>ServiceInfo</code>, id <code>github</code></td>
</tr>
<tr>
<td><strong>Action</strong></td>
<td>An event that happens inside a service and that we detect: “an issue is opened”.</td>
<td><code>ITriggerNode</code>, id <code>github.new_issue</code></td>
</tr>
<tr>
<td><strong>REAction</strong></td>
<td>A task we perform inside a service in response: “send a Discord message”.</td>
<td><code>IReactionNode</code>, id <code>discord.send_webhook_message</code></td>
</tr>
<tr>
<td><strong>AREA</strong></td>
<td>The smallest workflow: one action linked to one reaction.</td>
<td>an <code>Area</code> row whose definition has 1 trigger + 1 reaction</td>
</tr>
<tr>
<td><strong>Workflow</strong></td>
<td>One action, then several reactions, with at most one condition that splits into two branches. Every AREA is a workflow; we use the same table and the same engine for both.</td>
<td><code>Area</code> + <code>WorkflowDefinition</code></td>
</tr>
<tr>
<td><strong>Node</strong></td>
<td>One box of a workflow. Three kinds: <strong>trigger node</strong> (the action), <strong>condition node</strong> (the “Only if”), <strong>reaction node</strong>.</td>
<td><code>NodeDefinition</code> (instance in a workflow)</td>
</tr>
<tr>
<td><strong>Node type</strong></td>
<td>The reusable definition of a node: its id, parameters, the keys it publishes, its code. <code>github.new_issue</code> is a node type; “the trigger of my bug-triage workflow” is a node.</td>
<td><code>INodeType</code></td>
</tr>
<tr>
<td><strong>Connector</strong></td>
<td>The code package that implements one service: its node types, its HTTP client, its OAuth settings.</td>
<td>project <code>Area.Connectors.GitHub</code></td>
</tr>
<tr>
<td><strong>Trigger</strong></td>
<td>The node of a workflow that represents the action. Used loosely as “the action part”.</td>
<td>node with id <code>trigger</code></td>
</tr>
<tr>
<td><strong>Hook</strong></td>
<td>The background code that detects actions and starts workflows <strong>with nobody logged in</strong>. We have two kinds: polling (we ask the service regularly) and webhook (the service calls us).</td>
<td><code>HookScheduler</code> (BackgroundService)</td>
</tr>
<tr>
<td><strong>Event</strong></td>
<td>One occurrence detected by a hook, with a stable <strong>event key</strong> (e.g. <code>issue:2381946</code>) and a payload.</td>
<td><code>TriggerEvent</code></td>
</tr>
<tr>
<td><strong>Run</strong> (execution)</td>
<td>One execution of a workflow for one event. Has a status and a list of steps. Shown to the user as “executions”.</td>
<td><code>runs</code> row</td>
</tr>
<tr>
<td><strong>Run step</strong></td>
<td>The execution of one node inside a run: inputs after substitution, output, attempts, error.</td>
<td><code>run_steps</code> row</td>
</tr>
<tr>
<td><strong>Key path / reference</strong></td>
<td><code>&#123;&#123; trigger.title &#125;&#125;</code> or <code>&#123;&#123; archive.file_url &#125;&#125;</code>: a pointer to a value published by an earlier node. Replaced by data only, never evaluated as code.</td>
<td><code>TemplateResolver</code></td>
</tr>
<tr>
<td><strong>Service connection</strong> (user service token)</td>
<td>The delegated credentials a user gave us for a service (OAuth2 access + refresh token, or a Discord webhook URL). Encrypted at rest. “Subscribing to a service” in the product brief = creating a connection.</td>
<td><code>user_services</code> row</td>
</tr>
<tr>
<td><strong>Builder</strong></td>
<td>The web screen where a workflow is assembled. Ours is a 3-step wizard: <strong>When / Only if / Then</strong>.</td>
<td>Svelte route <code>/areas/new</code></td>
</tr>
<tr>
<td><strong>Dead letter</strong></td>
<td>A run that could not finish (retries exhausted or permanent error). Kept, inspectable, replayable.</td>
<td>run with status <code>dead_letter</code></td>
</tr>
</tbody>
</table>
<p>OIDC vs OAuth2 (the requirements keep the two apart): <strong>OIDC</strong> answers <em>who the user is</em> (log in to AREA with Google). <strong>OAuth2</strong> answers <em>what AREA may do on the user’s behalf</em> (read their GitHub issues). The same provider (Google) can appear in both, but they are two different flows and two different tables (<code>user_identities</code> vs <code>user_services</code>). How an OIDC identity becomes a local user, and the lifecycle of the stored OAuth2 tokens from consent to deletion, are written on <a href="/developer/identity">Identity linking and delegated credentials</a>.</p>
<hr>
<h2 id="2-how-an-area-works-end-to-end">2. How an AREA works end to end</h2>
<h3 id="the-mvp-example">The MVP example</h3>
<blockquote>
<p><strong>When</strong> a new issue is opened on <code>area-team/area</code> (GitHub)
<strong>Only if</strong> the issue has the label <code>bug</code>
<strong>Then</strong> post an alert on Discord <strong>and</strong> notify the tech lead’s phone (ntfy)
<strong>Otherwise</strong> post a simple “new issue” message on Discord.</p>
</blockquote>
<p>That is 1 trigger, 1 condition and 3 reaction nodes (2 on the “then” branch, 1 on the “else” branch). It satisfies the MVP requirement “a trigger, at least two reactions, and one condition”.</p>
<p>The Defense 2 demo runs the same shape with another condition: the issue <strong>title</strong> contains <code>urgent</code> (<code>&#123;&#123;trigger.title&#125;&#125;</code>, <code>contains</code>, <code>urgent</code>). Its step-by-step script is <code>src/mobile/DEMO.md</code>.</p>
<p>What runs in this tree today is the second shape without the condition: a new issue posts to Discord through a webhook, and an ntfy push follows when the title contains <code>urgent</code>. The Gmail reaction moved after the defence with the sign-in work, which is why the demo needs no OAuth2 connection.</p>
<h3 id="the-story-in-8-steps">The story in 8 steps</h3>
<ol>
<li><strong>Connect services (once).</strong> Only the services that act on a user's account need a connection. For Gmail, the user clicks <em>Connect Gmail</em>; the server answers with the URL of Google's OAuth2 consent page (<code>GET /connections/gmail/start</code>); Google redirects back to our server (<code>GET /connections/callback</code>) with a code; the server exchanges it for an access token and a refresh token (PKCE), <strong>encrypts them</strong> and stores them in <code>user_services</code>. GitHub goes through the same path (<code>GET /connections/github/start</code>, GitHub OAuth App configured with <code>GITHUB_OAUTH_*</code>). The web client starts both from the Services page (the mobile client does not offer the connection yet) and shows <code>GET /connections</code>: for each OAuth2 service, whether it is connected and which credential its nodes use (<code>user_grant</code>, <code>deployment_token</code> or <code>none</code>). The MVP workflow still needs no connection: a user without a GitHub grant reads public repositories with the server's token (<code>GITHUB_TOKEN</code>), ntfy needs no account, and the Discord webhook URL is a parameter of the reaction (<code>webhook_url</code>).</li>
<li><strong>Discover the catalogue.</strong> The builder reads <code>GET /about.json</code>: the list of services, their actions and reactions, their parameters (as JSON Schema) and the keys each one publishes. Nothing is hard-coded in the clients.</li>
<li><strong>Build the workflow.</strong> Wizard step <em>When</em>: pick <code>GitHub &gt; New issue</code>, fill <code>owner</code> and <code>repo</code>. Step <em>Only if</em>: pick <code>&#123;&#123;trigger.labels&#125;&#125;</code>, <code>contains</code>, <code>bug</code>. Step <em>Then</em> / <em>Otherwise</em>: add reactions and fill their fields; inserting a variable (<code>&#123;&#123;trigger.title&#125;&#125;</code>) is done by a picker that only proposes keys published by earlier nodes.</li>
<li><strong>Save and validate.</strong> The client sends the workflow as JSON (<code>POST /areas</code>). The server validates it (structure, node types, parameters, references, connected services) and stores it as one <code>jsonb</code> document. Invalid workflows are rejected with <code>400</code> and the errors keyed by the path of the faulty field, so nothing broken is ever stored.</li>
<li><strong>Detect (hook).</strong> A background service, the <code>HookScheduler</code>, wakes up every few seconds and picks the enabled workflows whose <code>next_poll_at</code> is due. For ours it calls GitHub (<code>GET /repos/area-team/area/issues</code>) with the server's GitHub token. Each new issue becomes an <strong>event</strong> with a stable key (<code>issue:&lt;github id&gt;</code>).</li>
<li><strong>Deduplicate.</strong> In one database transaction the scheduler inserts the event key into <code>seen_events</code> (unique on <code>area_id, event_key</code>) and creates a <code>runs</code> row in status <code>queued</code>. If the key already exists, the insert does nothing and no run is created: <strong>the same issue can never trigger twice</strong>, even after a restart or a crash.</li>
<li><strong>Execute.</strong> The <code>RunWorker</code> (another background service) claims the queued run and walks the nodes in order: evaluate the condition with the trigger’s data, choose the branch, then for each reaction substitute the <code>&#123;&#123;...&#125;&#125;</code> references and call the connector (<code>discord.send_webhook_message</code>, <code>ntfy.send_notification</code>). Each node is recorded as a <code>run_steps</code> row (input, output, status, attempts). Transient failures are retried with growing delays; a reaction already marked succeeded is never executed again.</li>
<li><strong>Show.</strong> Web and mobile clients read <code>GET /areas/&#123;id&#125;/runs</code>: “12:03 - succeeded - branch <em>then</em> - Discord ok, ntfy ok”. Mobile can enable/disable the workflow; it does not build workflows (the builder is web only by requirement).</li>
</ol>
<h3 id="sequence-diagram">Sequence diagram</h3>
<pre class="language-mermaid">{@html `<code class="language-mermaid">sequenceDiagram
    autonumber
    actor U as User
    participant W as Web client (Svelte)
    participant API as Area.Api
    participant DB as PostgreSQL
    participant H as HookScheduler (BackgroundService)
    participant R as RunWorker (BackgroundService)
    participant GH as GitHub API
    participant DC as Discord webhook
    participant GM as ntfy server
    participant GO as Google OAuth2
    participant M as Mobile client (Flutter)

    rect rgb(235, 242, 255)
    note over U,GO: 1. Connect a service that needs OAuth2 (once, Gmail here)
    U-&gt;&gt;W: Click &quot;Connect Gmail&quot;
    W-&gt;&gt;API: GET /connections/gmail/start
    API--&gt;&gt;W: 200, URL of accounts.google.com/o/oauth2/v2/auth (state, PKCE)
    U-&gt;&gt;GO: Consent
    GO-&gt;&gt;API: GET /connections/callback?code&amp;state
    API-&gt;&gt;GO: Exchange code for tokens
    API-&gt;&gt;DB: INSERT user_services (tokens encrypted with AES-GCM)
    end

    rect rgb(240, 255, 240)
    note over U,DB: 2-4. Build and save the workflow
    W-&gt;&gt;API: GET /about.json
    API--&gt;&gt;W: services, actions, reactions, params schema, outputs
    U-&gt;&gt;W: When / Only if / Then wizard
    W-&gt;&gt;API: POST /areas &#123; name, definition &#125;
    API-&gt;&gt;API: Validate (schema, node types, params, references, connections)
    API-&gt;&gt;DB: INSERT areas (definition jsonb, next_poll_at = now)
    API--&gt;&gt;W: 201 Created
    end

    rect rgb(255, 248, 235)
    note over H,GH: 5-6. Hook detects, dedup (nobody is logged in)
    loop every 5 s
        H-&gt;&gt;DB: SELECT due areas FOR UPDATE SKIP LOCKED
        H-&gt;&gt;GH: GET /repos/area-team/area/issues (If-None-Match: etag)
        GH--&gt;&gt;H: issue #42 &quot;Crash on login&quot;, labels [bug]
        H-&gt;&gt;DB: BEGIN, INSERT seen_events ON CONFLICT DO NOTHING, INSERT runs (queued), UPDATE cursor, COMMIT
    end
    end

    rect rgb(255, 240, 245)
    note over R,GM: 7. Execute the run
    R-&gt;&gt;DB: Claim queued run
    R-&gt;&gt;R: Condition labels contains &quot;bug&quot; = true, branch &quot;then&quot;
    R-&gt;&gt;DC: POST message &quot;[BUG] #42 Crash on login&quot;
    R-&gt;&gt;DB: run_steps alert_discord succeeded
    R-&gt;&gt;GM: POST notification to the lead’s topic
    R-&gt;&gt;DB: run_steps notify_lead succeeded, run succeeded
    end

    note over W,M: 8. Display
    M-&gt;&gt;API: GET /areas/&#123;id&#125;/runs
    API--&gt;&gt;M: [ &#123; status: succeeded, branch: then, steps: [...] &#125; ]</code>`}</pre>
<hr>
<h2 id="3-global-architecture">3. Global architecture</h2>
<h3 id="three-tiers">Three tiers</h3>
<table>
<thead>
<tr>
<th>Tier</th>
<th>What</th>
<th>Rule</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Presentation</strong></td>
<td>Svelte 5 web client (builder, services, runs), Flutter Android client (list, enable/disable, runs)</td>
<td>No business logic. Everything they show comes from the API or <code>about.json</code>.</td>
</tr>
<tr>
<td><strong>Application</strong></td>
<td>ASP.NET Core 10 process: HTTP API <strong>and</strong> the engine (hook scheduler + run worker as <code>BackgroundService</code>s), connectors</td>
<td>All rules live here: validation, execution, retries, security.</td>
</tr>
<tr>
<td><strong>Data</strong></td>
<td>PostgreSQL</td>
<td>Source of truth, including the work queue (queued runs). No broker.</td>
</tr>
</tbody>
</table>
<p>For the MVP the API and the engine run in <strong>one process / one container</strong> (simpler to deploy and debug). The engine only talks to the database and to connectors, never to HTTP request objects, so it can be moved into a separate <code>Area.Worker</code> host later without code changes (useful if we ever pick ENG-ASYNC or SYS-K8S). Running several instances is safe because claims use <code>FOR UPDATE SKIP LOCKED</code>.</p>
<h3 id="component-diagram">Component diagram</h3>
<pre class="language-mermaid">{@html `<code class="language-mermaid">flowchart LR
    subgraph Clients[&quot;Presentation&quot;]
        WEB[&quot;Web client&lt;br/&gt;Svelte 5 + Vite&lt;br/&gt;:8081&quot;]
        MOB[&quot;Mobile client&lt;br/&gt;Flutter (.apk)&quot;]
    end

    subgraph Server[&quot;Application: Area.Api container :8080&quot;]
        direction TB
        EP[&quot;HTTP endpoints&lt;br/&gt;(minimal API, OpenAPI)&quot;]
        AUTH[&quot;Auth&lt;br/&gt;local accounts, JWT&lt;br/&gt;(OIDC planned)&quot;]
        OAUTH[&quot;Service connections&lt;br/&gt;OAuth2 + token store&quot;]
        VAL[&quot;Workflow validator&lt;br/&gt;+ template references&quot;]
        REG[&quot;Node registry&lt;br/&gt;(built at startup)&quot;]
        ABOUT[&quot;about.json generator&quot;]
        subgraph Engine[&quot;Engine (BackgroundServices)&quot;]
            HS[&quot;HookScheduler&lt;br/&gt;polls due triggers&quot;]
            RW[&quot;RunWorker&lt;br/&gt;executes runs, retries&quot;]
        end
        subgraph Connectors[&quot;Connectors (one project each)&quot;]
            C1[&quot;Timer&quot;]
            C2[&quot;GitHub&quot;]
            C3[&quot;Discord&quot;]
            C4[&quot;ntfy&quot;]
            C5[&quot;Gmail (Drive, Calendar planned)&quot;]
        end
        CRYPTO[&quot;Token encryption&lt;br/&gt;AES-GCM, key from env&quot;]
    end

    DB[(&quot;PostgreSQL&lt;br/&gt;users, user_services,&lt;br/&gt;areas (jsonb), runs,&lt;br/&gt;run_steps, seen_events&quot;)]

    subgraph External[&quot;Third-party APIs&quot;]
        GHAPI[&quot;GitHub REST&quot;]
        DCAPI[&quot;Discord webhooks&quot;]
        NTAPI[&quot;ntfy server&quot;]
        GAPI[&quot;Google APIs&lt;br/&gt;(Gmail, Drive, Calendar)&quot;]
        IDP[&quot;OIDC provider&lt;br/&gt;(Google, planned)&quot;]
    end

    WEB -- &quot;REST + JSON&quot; --&gt; EP
    MOB -- &quot;REST + JSON&quot; --&gt; EP
    EP --&gt; AUTH &amp; OAUTH &amp; VAL &amp; ABOUT
    VAL --&gt; REG
    ABOUT --&gt; REG
    HS --&gt; REG
    RW --&gt; REG
    REG -. &quot;resolves node types&quot; .-&gt; Connectors
    OAUTH --&gt; CRYPTO
    EP &amp; HS &amp; RW &amp; OAUTH --&gt; DB
    C2 --&gt; GHAPI
    C3 --&gt; DCAPI
    C4 --&gt; NTAPI
    C5 --&gt; GAPI
    AUTH --&gt; IDP</code>`}</pre>
<h3 id="net-solution-layout">.NET solution layout</h3>
<pre class="language-undefined">{@html `<code class="language-undefined">src/server/
  Area.sln
  src/
    Area.Abstractions/        &lt;- the connector SDK: INodeType, ITriggerNode, IReactionNode,
                                 contexts, exceptions, ServiceInfo. No dependencies.
    Area.Core/
      Workflows/              &lt;- WorkflowDefinition records, WorkflowValidator
      Templating/             &lt;- TemplateResolver (&#123;&#123; path &#125;&#125; parsing, substitution)
      Registry/               &lt;- NodeRegistry, AddNode&lt;T&gt;() extension, startup checks
      Catalog/               &lt;- AboutJsonBuilder (about.json + JSON Schemas from registry)
    Area.Infrastructure/      &lt;- EF Core DbContext + migrations, repositories,
                                 TokenProtector (AES-GCM), OAuth2 client, ConnectionAccessor
    Area.Engine/              &lt;- the run worker, the scheduler and the reaction pipeline:
                                 HookScheduler, RunWorker, RunQueue, RetryPolicy
    Area.Connectors.Timer/
    Area.Connectors.GitHub/
    Area.Connectors.Discord/
    Area.Connectors.Ntfy/
    Area.Connectors.Gmail/    &lt;- Gmail, through the Google OAuth2 provider (Drive, Calendar planned)
    Area.Api/                 &lt;- Program.cs (composition root), endpoints, auth,
                                 hosts the engine BackgroundServices, OpenAPI
  tests/
    Area.Core.Tests/          &lt;- validator, templating, condition, retry policy (pure, fast)
    Area.Engine.Tests/        &lt;- RunExecutor with fake nodes (FakeReaction that fails N times)
    Area.Connectors.Tests/    &lt;- each connector against a fake HttpMessageHandler
    Area.Api.Tests/           &lt;- WebApplicationFactory + Testcontainers PostgreSQL,
                                 OpenAPI contract test, dedup race test</code>`}</pre>
<p>Dependency rules (checked by project references, so the compiler enforces them):</p>
<pre class="language-mermaid">{@html `<code class="language-mermaid">flowchart BT
    ABS[&quot;Area.Abstractions&quot;]
    CORE[&quot;Area.Core&quot;] --&gt; ABS
    CONN[&quot;Area.Connectors.*&quot;] --&gt; ABS
    INFRA[&quot;Area.Infrastructure&quot;] --&gt; CORE
    API[&quot;Area.Api&quot;] --&gt; CORE &amp; INFRA &amp; CONN</code>`}</pre>
<ul>
<li><strong>Connectors only reference <code>Area.Abstractions</code>.</strong> A connector cannot touch the engine, the database or another connector. This is what makes ENG-EXT true by construction.</li>
<li><strong><code>Area.Core</code> does not know any connector.</strong> It sees node types only through the registry.</li>
<li><strong><code>Area.Api</code> is the only place that knows everything</strong> (composition root): one line per connector in <code>Program.cs</code>.</li>
</ul>
<hr>
<h2
  id="4-how-services-actions-and-reactions-are-defined"
>4. How services, actions and reactions are defined</h2>
<p>The question: where does the list of services / actions / reactions live, with their parameters and outputs, and how is it linked to the code that runs them? Whatever we choose, <strong>the behaviour (calling GitHub) is always C# code</strong>: no option avoids writing a handler. The options differ on where the <strong>description</strong> lives.</p>
<h3
  id="option-a-static-manifest-files-c-handlers"
>Option A: static manifest files + C# handlers</h3>
<pre class="language-undefined">{@html `<code class="language-undefined">services/github.json         # or .yaml</code>`}</pre>
<pre class="language-json">{@html `<code class="language-json"><span class="token punctuation">&#123;</span>
  <span class="token property">"name"</span><span class="token operator">:</span> <span class="token string">"github"</span><span class="token punctuation">,</span> <span class="token property">"auth"</span><span class="token operator">:</span> <span class="token string">"oauth2"</span><span class="token punctuation">,</span>
  <span class="token property">"actions"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token punctuation">&#123;</span>
    <span class="token property">"name"</span><span class="token operator">:</span> <span class="token string">"issue_opened"</span><span class="token punctuation">,</span> <span class="token property">"handler"</span><span class="token operator">:</span> <span class="token string">"GitHubIssueOpened"</span><span class="token punctuation">,</span>
    <span class="token property">"params"</span><span class="token operator">:</span>  <span class="token punctuation">&#123;</span> <span class="token property">"repository"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"required"</span><span class="token operator">:</span> <span class="token boolean">true</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
    <span class="token property">"outputs"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"title"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"labels"</span><span class="token operator">:</span> <span class="token string">"array&lt;string>"</span> <span class="token punctuation">&#125;</span>
  <span class="token punctuation">&#125;</span><span class="token punctuation">]</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p>At startup the server reads the files, finds each <code>handler</code> class by name, and serves <code>about.json</code> from the files.</p>
<h3
  id="option-b-code-first-registry-c-types-are-the-source-of-truth"
>Option B: code-first registry (C# types are the source of truth)</h3>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">IssueOpenedParams</span><span class="token punctuation">(</span>
    <span class="token punctuation">[</span><span class="token attribute"><span class="token target keyword">property</span><span class="token punctuation">:</span> <span class="token class-name">Description</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"Owner of the repository (user or organisation)"</span><span class="token punctuation">)</span></span></span><span class="token punctuation">]</span> <span class="token class-name"><span class="token keyword">string</span></span> Owner<span class="token punctuation">,</span>
    <span class="token punctuation">[</span><span class="token attribute"><span class="token target keyword">property</span><span class="token punctuation">:</span> <span class="token class-name">Description</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"Name of the repository"</span><span class="token punctuation">)</span></span></span><span class="token punctuation">]</span> <span class="token class-name"><span class="token keyword">string</span></span> Repo<span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">IssueOpenedOutput</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">int</span></span> Number<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span></span> Title<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span></span> Url<span class="token punctuation">,</span>
    <span class="token class-name"><span class="token keyword">string</span></span> Author<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span><span class="token punctuation">[</span><span class="token punctuation">]</span></span> Labels<span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">class</span> <span class="token class-name">IssueOpenedTrigger</span> <span class="token punctuation">:</span> <span class="token type-list"><span class="token class-name">Trigger<span class="token punctuation">&lt;</span>IssueOpenedParams<span class="token punctuation">,</span> IssueOpenedOutput<span class="token punctuation">></span></span></span>
<span class="token punctuation">&#123;</span>
    <span class="token keyword">public</span> <span class="token keyword">override</span> <span class="token return-type class-name"><span class="token keyword">string</span></span> Type <span class="token operator">=></span> <span class="token string">"github.new_issue"</span><span class="token punctuation">;</span>
    <span class="token keyword">public</span> <span class="token keyword">override</span> <span class="token return-type class-name"><span class="token keyword">string</span></span> Description <span class="token operator">=></span> <span class="token string">"Fires when an issue is opened in a repository."</span><span class="token punctuation">;</span>
    <span class="token comment">// PollAsync(...) implementation</span>
<span class="token punctuation">&#125;</span>

<span class="token comment">// registration, in the connector</span>
services<span class="token punctuation">.</span><span class="token generic-method"><span class="token function">AddNode</span><span class="token generic class-name"><span class="token punctuation">&lt;</span>IssueOpenedTrigger<span class="token punctuation">></span></span></span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">;</span></code>`}</pre>
<p>At startup, DI builds the <code>NodeRegistry</code>. <code>about.json</code>, the parameter JSON Schemas (via .NET’s <code>JsonSchemaExporter</code>) and the list of published keys are <strong>generated</strong> from the registered types.</p>
<h3
  id="option-c-everything-in-the-database-admin-defined"
>Option C: everything in the database (admin-defined)</h3>
<p>Tables <code>services</code>, <code>node_types</code>, <code>node_params</code>, <code>node_outputs</code>, filled by an admin screen or seed scripts. <code>about.json</code> is a query. The code still needs a handler per node type, looked up by a <code>handler_key</code> column.</p>
<h3
  id="option-d-hybrid-code-first-resource-files-for-text"
>Option D: hybrid (code-first + resource files for text)</h3>
<p>Option B for everything structural (ids, params, outputs, code), plus <code>.resx</code> / JSON resource files for human text (descriptions in FR/EN), looked up by node type id.</p>
<h3 id="comparison">Comparison</h3>
<table>
<thead>
<tr>
<th>Criterion</th>
<th>A. Manifest files</th>
<th>B. Code-first</th>
<th>C. Database</th>
<th>D. Hybrid (B + text files)</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Add a connector</strong></td>
<td>Write JSON + C# class; two places to keep in sync</td>
<td>Write C# classes + 1 registration line</td>
<td>Insert rows + write C# class + deploy both</td>
<td>Same as B + translation entries</td>
</tr>
<tr>
<td><strong>Type safety</strong></td>
<td>None between JSON and C#: a renamed param breaks at runtime</td>
<td>Compiler checks params and outputs; handler gets a typed record</td>
<td>None; rows and code drift silently</td>
<td>Same as B</td>
</tr>
<tr>
<td><strong>about.json generation</strong></td>
<td>Easy (serve the files)</td>
<td>Generated from the registry</td>
<td>Generated by query</td>
<td>Generated from registry + texts</td>
</tr>
<tr>
<td><strong>Save-time validation</strong></td>
<td>Needs a custom mini-schema language</td>
<td>JSON Schema generated from the record + <code>[Required]</code>, regex; custom <code>Validate()</code> for the rest</td>
<td>Custom language in rows</td>
<td>Same as B</td>
</tr>
<tr>
<td><strong>Outputs declared for references</strong></td>
<td>Declared by hand, can lie</td>
<td>Derived from the output record, cannot lie: the handler must return that type</td>
<td>Declared by hand</td>
<td>Same as B</td>
</tr>
<tr>
<td><strong>Hot reload</strong></td>
<td>Descriptions yes; new behaviour no (code)</td>
<td>No, rebuild + restart (fine for us)</td>
<td>Metadata yes; behaviour no</td>
<td>Texts yes, rest no</td>
</tr>
<tr>
<td><strong>Maintainability</strong></td>
<td>Two sources of truth</td>
<td>One source of truth</td>
<td>Two sources of truth + migrations of the catalogue</td>
<td>One source of truth for structure</td>
</tr>
<tr>
<td><strong>Testability</strong></td>
<td>Must test file/code consistency</td>
<td>One unit test can enumerate the registry and check every node</td>
<td>Needs a DB to test the catalogue</td>
<td>Same as B</td>
</tr>
<tr>
<td><strong>ENG-EXT “no second hard-coded catalogue”</strong></td>
<td>The manifest is a second catalogue next to the code</td>
<td>Yes: the code is the only catalogue</td>
<td>DB is a second catalogue</td>
<td>Yes</td>
</tr>
<tr>
<td><strong>Effort for us (4 students, 3 weeks)</strong></td>
<td>Medium</td>
<td>Low-medium: ~200 lines of base classes once</td>
<td>High (admin UI, seeds)</td>
<td>B + small</td>
</tr>
</tbody>
</table>
<h3
  id="recommendation-b-now-d-when-we-translate-descriptions"
>Recommendation: B now, D when we translate descriptions</h3>
<p><strong>Code-first registry</strong> (see <a href="/developer/adr-connectors">decision 01</a>).</p>
<ul>
<li>The behaviour has to be C# anyway, so putting the description next to it gives <strong>one source of truth</strong>. With A or C, the day someone renames <code>repository</code> to <code>repo</code> in one place only, the workflow saves fine and crashes at 3 a.m. in the hook.</li>
<li>It matches ENG-EXT word for word: <em>“Node implementations respect a common, documented interface covering validation and execution”</em> (<code>INodeType</code> + <code>Validate</code> + <code>ExecuteAsync</code>/<code>PollAsync</code>), <em>“register at start up … no dynamic loading”</em> (<code>AddNode&lt;T&gt;()</code> in DI, no plugin DLL loading), <em>“adding the last node type did not change the engine: its commit touches only the new node and its registration”</em> (a new file + one line), <em>“appears in about.json without a second hard-coded catalogue”</em> (generated).</li>
<li>Declared outputs come from a C# record, so the save-time check “references outside the declaration are rejected” is reliable.</li>
<li>Cost we accept: adding or editing a node needs a rebuild and redeploy (no hot reload). For a school project deployed with Docker Compose, that is a non-issue.</li>
<li>Translations: clients already need FR/EN. Short term, clients translate catalogue entries with keys derived from the node type id (<code>node.github.new_issue.description</code>) and fall back to the English <code>description</code> from <code>about.json</code>. If that becomes painful, move to D (server-side <code>.resx</code>, <code>Accept-Language</code>).</li>
</ul>
<hr>
<h2 id="5-how-a-users-area-is-stored">5. How a user’s AREA is stored</h2>
<h3 id="three-ways-to-store-a-workflow">Three ways to store a workflow</h3>
<table>
<thead>
<tr>
<th></th>
<th>Fully relational</th>
<th><strong>jsonb definition</strong></th>
<th>Hybrid (recommended)</th>
</tr>
</thead>
<tbody>
<tr>
<td>Shape</td>
<td><code>areas</code>, <code>area_nodes(area_id, position, branch, type)</code>, <code>area_node_params(node_id, key, value)</code></td>
<td><code>areas.definition jsonb</code> holds the whole graph</td>
<td><code>definition jsonb</code> for the graph + real columns for what the scheduler queries (<code>enabled</code>, <code>trigger_type</code>, <code>next_poll_at</code>, <code>trigger_state</code>)</td>
</tr>
<tr>
<td>Save a workflow</td>
<td>Many inserts, delete/reinsert on edit</td>
<td>One row</td>
<td>One row</td>
</tr>
<tr>
<td>Params of different shapes per node type</td>
<td>EAV table (<code>key</code>, <code>value text</code>): ugly, untyped</td>
<td>Natural (JSON object)</td>
<td>Natural</td>
</tr>
<tr>
<td>Validation</td>
<td>Spread across constraints and code</td>
<td>One validator on one document</td>
<td>One validator on one document</td>
</tr>
<tr>
<td>Versioning / export</td>
<td>Hard</td>
<td><code>schemaVersion</code> field; export = copy the JSON</td>
<td>Same</td>
</tr>
<tr>
<td>Query “which areas poll GitHub now?”</td>
<td>Join</td>
<td>jsonb query, harder to index</td>
<td>Indexed columns</td>
</tr>
<tr>
<td>Referential integrity inside the graph</td>
<td>FKs</td>
<td>App-level (validator)</td>
<td>App-level (validator)</td>
</tr>
<tr>
<td>Same format as the API body</td>
<td>No, mapping layer</td>
<td>Yes</td>
<td>Yes</td>
</tr>
</tbody>
</table>
<p>Recommendation: <strong>hybrid</strong> (see <a href="/developer/adr-workflow-storage">decision 02</a>). The graph is small (≤ ~25 nodes), always loaded and saved as a whole, never queried node by node: a document is the right fit. What the scheduler and the UI filter on becomes real columns. Executions (<code>runs</code>, <code>run_steps</code>) are fully relational because we query them a lot and need the uniqueness constraints.</p>
<h3
  id="the-workflow-format-schemaversion-1"
>The workflow format (schemaVersion 1)</h3>
<p>The requirements bound the shape: linear chain, at most one condition, two branches, no nesting, no merge. Instead of a generic graph (<code>nodes</code> + <code>edges</code>) that we would then have to check for cycles, merges and nesting, <strong>the format makes invalid shapes impossible to write</strong>:</p>
<pre class="language-undefined">{@html `<code class="language-undefined">trigger -&gt; steps[] -&gt; condition? -&gt; then[] | else[]</code>`}</pre>
<pre class="language-json">{@html `<code class="language-json"><span class="token punctuation">&#123;</span>
  <span class="token property">"schemaVersion"</span><span class="token operator">:</span> <span class="token number">1</span><span class="token punctuation">,</span>
  <span class="token property">"trigger"</span><span class="token operator">:</span>   <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"trigger"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"&lt;service>.&lt;action>"</span><span class="token punctuation">,</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"steps"</span><span class="token operator">:</span>     <span class="token punctuation">[</span> <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"..."</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"&lt;service>.&lt;reaction>"</span><span class="token punctuation">,</span> <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">]</span><span class="token punctuation">,</span>
  <span class="token property">"condition"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"..."</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"core.condition"</span><span class="token punctuation">,</span>
                 <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"left"</span><span class="token operator">:</span> <span class="token string">"&#123;&#123; ref &#125;&#125;"</span><span class="token punctuation">,</span> <span class="token property">"operator"</span><span class="token operator">:</span> <span class="token string">"contains"</span><span class="token punctuation">,</span> <span class="token property">"right"</span><span class="token operator">:</span> <span class="token string">"..."</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"then"</span><span class="token operator">:</span>      <span class="token punctuation">[</span> <span class="token comment">/* reaction nodes */</span> <span class="token punctuation">]</span><span class="token punctuation">,</span>
  <span class="token property">"else"</span><span class="token operator">:</span>      <span class="token punctuation">[</span> <span class="token comment">/* reaction nodes */</span> <span class="token punctuation">]</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<table>
<thead>
<tr>
<th>Rule</th>
<th>How it is enforced</th>
</tr>
</thead>
<tbody>
<tr>
<td>Exactly one trigger, first</td>
<td><code>trigger</code> is a single object, id <code>trigger</code> (schema)</td>
</tr>
<tr>
<td>Normal chain is linear</td>
<td><code>steps</code> is an array (schema)</td>
</tr>
<tr>
<td>At most one condition, not nested</td>
<td><code>condition</code> is a single optional object; <code>then</code>/<code>else</code> items are reaction nodes only (schema)</td>
</tr>
<tr>
<td>Condition has two successors</td>
<td><code>condition</code> requires <code>then</code> and <code>else</code> (schema <code>dependentRequired</code>)</td>
</tr>
<tr>
<td>Branches end the workflow, never merge</td>
<td>Nothing exists after <code>then</code>/<code>else</code> (schema)</td>
</tr>
<tr>
<td>No condition and a single reaction is valid</td>
<td><code>steps</code> with 1 item, no condition (schema)</td>
</tr>
<tr>
<td>No structural maximum of 4</td>
<td>Arrays are unbounded except a sanity limit of 20 per list (configurable)</td>
</tr>
<tr>
<td><strong>Empty branch is valid</strong> (<a href="/developer/adr-workflow-storage">decision 02</a>)</td>
<td><code>then: []</code> or <code>else: []</code> means “do nothing, end the run as succeeded”</td>
</tr>
<tr>
<td>At least one reaction somewhere</td>
<td>Without condition, <code>steps</code> must be non-empty (schema); with condition, checked by the validator</td>
</tr>
<tr>
<td>Node ids unique</td>
<td>Validator</td>
</tr>
</tbody>
</table>
<p>Full MVP example: <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/mvp-bug-triage.json"
><code>explorations/area-format/mvp-bug-triage.json</code></a>. The API body wraps it:</p>
<pre class="language-json">{@html `<code class="language-json">POST /areas
<span class="token punctuation">&#123;</span>
  <span class="token property">"name"</span><span class="token operator">:</span> <span class="token string">"Bug triage"</span><span class="token punctuation">,</span>
  <span class="token property">"definition"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
    <span class="token property">"schemaVersion"</span><span class="token operator">:</span> <span class="token number">1</span><span class="token punctuation">,</span>
    <span class="token property">"trigger"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
      <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"trigger"</span><span class="token punctuation">,</span>
      <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"github.new_issue"</span><span class="token punctuation">,</span>
      <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"owner"</span><span class="token operator">:</span> <span class="token string">"area-team"</span><span class="token punctuation">,</span> <span class="token property">"repo"</span><span class="token operator">:</span> <span class="token string">"area"</span> <span class="token punctuation">&#125;</span>
    <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
    <span class="token property">"steps"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token punctuation">]</span><span class="token punctuation">,</span>
    <span class="token property">"condition"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
      <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"is_bug"</span><span class="token punctuation">,</span>
      <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"core.condition"</span><span class="token punctuation">,</span>
      <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"left"</span><span class="token operator">:</span> <span class="token string">"&#123;&#123;trigger.labels&#125;&#125;"</span><span class="token punctuation">,</span> <span class="token property">"operator"</span><span class="token operator">:</span> <span class="token string">"contains"</span><span class="token punctuation">,</span> <span class="token property">"right"</span><span class="token operator">:</span> <span class="token string">"bug"</span> <span class="token punctuation">&#125;</span>
    <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
    <span class="token property">"then"</span><span class="token operator">:</span> <span class="token punctuation">[</span>
      <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"alert_discord"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_webhook_message"</span><span class="token punctuation">,</span>
        <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"webhook_url"</span><span class="token operator">:</span> <span class="token string">"&lt;Discord webhook URL&gt;"</span><span class="token punctuation">,</span> <span class="token property">"content"</span><span class="token operator">:</span> <span class="token string">"[BUG] #&#123;&#123;trigger.number&#125;&#125; &#123;&#123;trigger.title&#125;&#125; (opened by &#123;&#123;trigger.author&#125;&#125;)&#92;n&#123;&#123;trigger.url&#125;&#125;"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
      <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"notify_lead"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"ntfy.send_notification"</span><span class="token punctuation">,</span>
        <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"topic"</span><span class="token operator">:</span> <span class="token string">"area-team-lead"</span><span class="token punctuation">,</span> <span class="token property">"title"</span><span class="token operator">:</span> <span class="token string">"[BUG] &#123;&#123;trigger.title&#125;&#125;"</span><span class="token punctuation">,</span>
                    <span class="token property">"message"</span><span class="token operator">:</span> <span class="token string">"A bug was reported by &#123;&#123;trigger.author&#125;&#125;.&#92;nOpen it: &#123;&#123;trigger.url&#125;&#125;"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span>
    <span class="token punctuation">]</span><span class="token punctuation">,</span>
    <span class="token property">"else"</span><span class="token operator">:</span> <span class="token punctuation">[</span>
      <span class="token punctuation">&#123;</span> <span class="token property">"id"</span><span class="token operator">:</span> <span class="token string">"info_discord"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"discord.send_webhook_message"</span><span class="token punctuation">,</span>
        <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"webhook_url"</span><span class="token operator">:</span> <span class="token string">"&lt;Discord webhook URL&gt;"</span><span class="token punctuation">,</span> <span class="token property">"content"</span><span class="token operator">:</span> <span class="token string">"New issue #&#123;&#123;trigger.number&#125;&#125;: &#123;&#123;trigger.title&#125;&#125;&#92;n&#123;&#123;trigger.url&#125;&#125;"</span> <span class="token punctuation">&#125;</span> <span class="token punctuation">&#125;</span>
    <span class="token punctuation">]</span>
  <span class="token punctuation">&#125;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p>The final-defense example with <strong>4 reactions on one path</strong> and data passed <strong>from a reaction to the next</strong> (<code>&#123;&#123;archive.file_url&#125;&#125;</code> produced by Drive, used by Discord and Gmail) is in <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/final-bug-triage-4-reactions.json"
><code>explorations/area-format/final-bug-triage-4-reactions.json</code></a>.</p>
<h3 id="data-between-nodes-templating">Data between nodes (templating)</h3>
<ul>
<li>Syntax: <code>&#123;&#123; nodeId.key &#125;&#125;</code>, regex <code>\&#123;\&#123;\s*([a-z][a-z0-9_]*(\.[A-Za-z0-9_]+)+)\s*\&#125;\&#125;</code>. <code>trigger</code> is the id of the trigger node. Outputs are flat in v1 (no <code>trigger.user.login</code>).</li>
<li>Each node type <strong>declares</strong> the keys it publishes (its output record, listed in <code>about.json</code> as <code>outputs</code>).</li>
<li><strong>Save time:</strong> every reference must point to a node that runs <em>before</em> the current one <em>on the same path</em> (a node in <code>then</code> cannot reference a node in <code>else</code>, the trigger reads nothing, the condition’s own result is not readable), and to a key that node declares in its <code>about.json</code> <code>outputs</code>. Below a declared key, a digit key indexes an <code>array&lt;…&gt;</code> output (<code>&#123;&#123;trigger.labels.0&#125;&#125;</code>) and any key is accepted under an <code>object</code> output. Otherwise: <code>400</code>, with the message listed under the path of the faulty field in <code>errors</code> (format below) and the code <code>unknown_reference</code>; the message names the first path that is not declared and lists the accepted references when there are only a few. A badly written <code>&#123;&#123;...&#125;&#125;</code> gets <code>invalid_reference</code>.</li>
<li><strong>Runtime, missing value</strong> (declared but null at runtime): replaced by an empty string and a warning is stored in the run step. If a parameter that is <strong>required</strong> by the node becomes empty after substitution, the step fails with the permanent error <code>missing_value</code> (no retry). Same input always gives the same result: deterministic.</li>
<li><strong>Rendering:</strong> strings as-is, numbers/booleans with invariant culture, arrays of strings joined with <code>", "</code>, other values as compact JSON.</li>
<li><strong>Data only, never code:</strong> single pass, plain string replacement. A value that itself contains <code>&#123;&#123;...&#125;&#125;</code> (an issue titled <code>&#123;&#123;trigger.author&#125;&#125;</code>) is inserted literally and <strong>not</strong> expanded again. No expression language, no <code>eval</code>. Escaping for the target format (HTML mail, Markdown) is the reaction’s job.</li>
<li><strong>Condition:</strong> <code>left</code> is exactly one reference; <code>right</code> a literal. String comparisons are case-insensitive (ordinal). <code>contains</code> on an array means “has an element equal to”; on a string, “has a substring”. <code>greater_than</code>/<code>less_than</code> parse both sides as numbers, otherwise the condition is <code>false</code> and a warning is recorded. The condition is recorded as a run step with output <code>&#123; "result": true &#125;</code>, so the history shows which branch ran.</li>
</ul>
<h3 id="validation-approach-two-layers">Validation approach (two layers)</h3>
<ol>
<li><strong>Structural:</strong> <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/workflow.schema.json"
><code>workflow.schema.json</code></a> (JSON Schema 2020-12). The server applies it by deserializing into C# records (<code>WorkflowDefinition</code>) with <code>JsonSerializerOptions &#123; UnmappedMemberHandling = Disallow &#125;</code> plus checks equivalent to the schema; the same schema file is published for the web client so the builder can check before sending. (Optional: validate with the <code>JsonSchema.Net</code> package in a CI test that runs both examples against the schema, so the file never drifts.)</li>
<li><strong>Semantic, in C#</strong> (<code>WorkflowValidator</code>), returning all errors at once:
<ul>
<li>node types exist in the registry and are of the right kind (trigger in <code>trigger</code>, reactions elsewhere);</li>
<li><code>params</code> valid against the node type: generated JSON Schema + the node’s own <code>Validate()</code> (e.g. <code>owner</code> and <code>repo</code> must match GitHub’s name patterns);</li>
<li>references valid (see above);</li>
<li>ids unique, at least one reaction;</li>
<li>the user has a connection for every service used (e.g. GitHub).</li>
</ul>
</li>
</ol>
<p>Error format: an RFC 9457 problem details body with status <code>400</code> and three members with the same keys (the path of each faulty field) in the same order. <code>errors</code> holds the French message for the API’s own readers; <code>codes</code> the stable machine code of each message (<code>unknown_node_type</code>, <code>missing_field</code>, <code>out_of_range</code>, …, never translated nor renamed); <code>params</code> the values of each message as text (<code>field</code>, <code>min</code>, <code>max</code>, <code>unit</code>, <code>type</code>, <code>id</code>, <code>value</code>, <code>allowed</code>, <code>supported</code>). Answer to a <code>POST /areas</code> whose trigger type is not registered and whose name is too long:</p>
<pre class="language-json">{@html `<code class="language-json">HTTP <span class="token number">400</span>
<span class="token punctuation">&#123;</span>
  <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"https://tools.ietf.org/html/rfc9110#section-15.5.1"</span><span class="token punctuation">,</span>
  <span class="token property">"title"</span><span class="token operator">:</span> <span class="token string">"Requête invalide"</span><span class="token punctuation">,</span>
  <span class="token property">"status"</span><span class="token operator">:</span> <span class="token number">400</span><span class="token punctuation">,</span>
  <span class="token property">"errors"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
    <span class="token property">"definition.trigger.type"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token string">"Le type de nœud 'gmail.archive' n'existe pas : choisissez un type publié dans about.json."</span><span class="token punctuation">]</span><span class="token punctuation">,</span>
    <span class="token property">"name"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token string">"Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés)."</span><span class="token punctuation">]</span>
  <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"codes"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
    <span class="token property">"definition.trigger.type"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token string">"unknown_node_type"</span><span class="token punctuation">]</span><span class="token punctuation">,</span>
    <span class="token property">"name"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token string">"name_length"</span><span class="token punctuation">]</span>
  <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
    <span class="token property">"definition.trigger.type"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"gmail.archive"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">]</span><span class="token punctuation">,</span>
    <span class="token property">"name"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token punctuation">&#123;</span> <span class="token property">"min"</span><span class="token operator">:</span> <span class="token string">"1"</span><span class="token punctuation">,</span> <span class="token property">"max"</span><span class="token operator">:</span> <span class="token string">"100"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">]</span>
  <span class="token punctuation">&#125;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p>The clients write the message themselves from the code and its params, in the language the user picked (web: <code>src/lib/api/validation-messages.js</code> and the <code>validation_*</code> messages of <code>messages/en.json</code> and <code>fr.json</code>; mobile: the <code>.arb</code> files). A known code is always shown translated, with a generic sentence when a param it needs is absent; only a code the client does not know falls back to the French text of <code>errors</code>. A new code therefore needs its sentences in both clients, and an old client keeps working because <code>errors</code> and <code>codes</code> did not change shape.</p>
<p>Versioning: <code>schemaVersion</code> is stored in the document. A future v2 gets a C# migration function <code>v1 -&gt; v2</code> applied when loading; old documents keep working.</p>
<hr>
<h2 id="6-data-model">6. Data model</h2>
<blockquote>
<p>Plain-language version, with a step-by-step example and the SQL: <strong><a href="/developer/database">database.md</a></strong>.</p>
</blockquote>
<pre class="language-mermaid">{@html `<code class="language-mermaid">erDiagram
    users ||--o&#123; user_identities : &quot;logs in with (OIDC)&quot;
    users ||--o&#123; user_services : &quot;connects (OAuth2)&quot;
    users ||--o&#123; areas : owns
    areas ||--o&#123; runs : &quot;has executions&quot;
    areas ||--o&#123; seen_events : &quot;remembers&quot;
    runs ||--o&#123; run_steps : &quot;contains&quot;

    users &#123;
        uuid id PK
        text email UK
        text password_hash &quot;null if OIDC only&quot;
        timestamptz email_confirmed_at
        text locale &quot;fr or en&quot;
        timestamptz created_at
    &#125;
    user_identities &#123;
        uuid id PK
        uuid user_id FK
        text provider &quot;google&quot;
        text subject &quot;OIDC sub, UK with provider&quot;
    &#125;
    user_services &#123;
        uuid id PK
        uuid user_id FK
        text service_id &quot;github, discord&quot;
        text external_account &quot;login or email shown in UI&quot;
        bytea access_token_enc &quot;AES-GCM&quot;
        bytea refresh_token_enc &quot;AES-GCM, nullable&quot;
        timestamptz expires_at
        text scopes
        text status &quot;active, needs_reconnect&quot;
        int key_version &quot;for key rotation&quot;
    &#125;
    areas &#123;
        uuid id PK
        uuid user_id FK
        text name
        bool enabled
        jsonb definition &quot;workflow document&quot;
        int definition_version &quot;incremented on each edit&quot;
        text trigger_type &quot;copied from definition, indexed&quot;
        int poll_interval_seconds
        timestamptz next_poll_at &quot;indexed&quot;
        jsonb trigger_state &quot;poll cursor, e.g. etag, last issue number&quot;
        timestamptz created_at
    &#125;
    runs &#123;
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb definition_snapshot &quot;definition used by this run&quot;
        jsonb trigger_output &quot;event payload&quot;
        text status &quot;queued, running, waiting_retry, succeeded, failed, dead_letter&quot;
        text branch &quot;then, else, null&quot;
        timestamptz next_attempt_at
        text error_code
        timestamptz created_at
        timestamptz finished_at
    &#125;
    run_steps &#123;
        uuid id PK
        uuid run_id FK
        text node_id &quot;UK with run_id&quot;
        text node_type
        text status &quot;running, succeeded, failed, unknown&quot;
        int attempts
        text idempotency_key &quot;run_id:node_id, UK&quot;
        jsonb input &quot;params after substitution&quot;
        jsonb output &quot;published keys&quot;
        text error_code
        text error_message
        timestamptz started_at
        timestamptz finished_at
    &#125;
    seen_events &#123;
        uuid area_id PK
        text event_key PK
        timestamptz seen_at
    &#125;</code>`}</pre>
<p>Not shown: <code>email_confirmations</code>, <code>refresh_tokens</code> (app sessions), <code>oauth_states</code> (pending OAuth2 <code>state</code> + PKCE verifier, short-lived). They are plain auth tables.</p>
<h3 id="key-choices">Key choices</h3>
<ul>
<li><strong><code>seen_events (area_id, event_key)</code> primary key = deduplication.</strong> The database, not our code, guarantees that an event is accepted once. Two scheduler instances racing on the same issue: one insert wins, the other gets 0 rows and stops. We test exactly that race (planned spike in <a
  href="/developer/persistence"
>persistence.md</a>).</li>
<li><strong>Seen events and runs are created in the same transaction.</strong> Either both exist or neither: no “seen but never run”, no “run twice”.</li>
<li><strong>Why <code>seen_events</code> separate from <code>runs</code>?</strong> (1) The first poll after activation marks existing issues as seen <strong>without</strong> creating runs (otherwise enabling a workflow on a repo with 30 open issues fires 30 times). (2) We can delete old runs (history retention) without forgetting which events were seen.</li>
<li><strong><code>definition_snapshot</code> in <code>runs</code>:</strong> editing a workflow while a run waits for a retry must not change what that run does. A replay is the exception: it takes the workflow as it is when the user replays it, so a cause that was in the workflow can be fixed before. The steps that already succeeded are matched by node id and still skipped.</li>
<li><strong>Tokens:</strong> encrypted with AES-GCM (<code>System.Security.Cryptography.AesGcm</code>), key from the environment (<code>TOKEN_ENCRYPTION_KEY</code>, never in the repo or the database), <code>key_version</code> for rotation (SEC-CRYPTO). The Discord webhook URL is a credential too and should live here, not in the workflow JSON; today the reaction takes it as a parameter, so it is stored in the workflow JSON in clear (see the SEC-CRYPTO evidence note).</li>
<li><strong>Indexes:</strong> <code>areas (next_poll_at) WHERE enabled</code>, <code>runs (status, next_attempt_at)</code>, <code>runs (area_id, created_at DESC)</code>.</li>
</ul>
<h3
  id="idempotency-in-one-paragraph-eng-retry"
>Idempotency in one paragraph (ENG-RETRY)</h3>
<p>Three layers protect against duplicate side effects: (1) <strong>event level</strong>: <code>seen_events</code> primary key, one run per event; (2) <strong>step level</strong>: <code>run_steps (run_id, node_id)</code> is unique and a step in status <code>succeeded</code> is never executed again, by retries or by a replay; (3) <strong>external call level</strong>: each reaction receives an <code>IdempotencyKey = "&#123;runId&#125;:&#123;nodeId&#125;"</code>; when the outcome of a call is unknown (timeout after sending), the engine asks the reaction “did this key already produce an effect?” before retrying, or refuses to retry blindly (section 7).</p>
<hr>
<h2 id="7-hooks-and-engine-execution-model">7. Hooks and engine execution model</h2>
<h3 id="polling-vs-webhooks">Polling vs webhooks</h3>
<table>
<thead>
<tr>
<th></th>
<th>Polling (we ask)</th>
<th>Webhook (service calls us)</th>
</tr>
</thead>
<tbody>
<tr>
<td>Works on a laptop with Docker Compose</td>
<td>Yes</td>
<td>No: needs a public HTTPS URL (tunnel)</td>
</tr>
<tr>
<td>Latency</td>
<td>Poll interval (30-60 s)</td>
<td>Seconds</td>
</tr>
<tr>
<td>API quota</td>
<td>Costs calls (GitHub: 5000/h per user, 304 responses with ETag are free)</td>
<td>Free</td>
</tr>
<tr>
<td>Lost events if we are down</td>
<td>No, the next poll catches up (cursor)</td>
<td>Yes, unless the service retries</td>
</tr>
<tr>
<td>Services supporting it</td>
<td>All with a list API</td>
<td>GitHub yes, Gmail via Pub/Sub (complex), Discord no</td>
</tr>
<tr>
<td>Security</td>
<td>Outbound calls only</td>
<td>Must verify signatures (GitHub HMAC <code>X-Hub-Signature-256</code>)</td>
</tr>
</tbody>
</table>
<p>Decision (<a href="/developer/adr-engine">decision 03</a>): <strong>polling for every trigger</strong>. Webhooks are an optional final-product addition for GitHub; they would feed the <strong>same</strong> pipeline (event key -> <code>seen_events</code> -> run), so the dedup and engine are unchanged.</p>
<h3 id="per-trigger-interval">Per-trigger interval</h3>
<p>Each trigger type declares <code>DefaultPollInterval</code> (Timer: aligned on its own ticks, GitHub: 60 s, as published in <code>about.json</code>). Stored per area in <code>poll_interval_seconds</code>, with a server-wide minimum (config <code>Hooks:MinPollIntervalSeconds = 15</code>) to protect quotas. After each poll: <code>next_poll_at = now + interval</code>. On a <code>429</code> / rate-limit response: <code>next_poll_at = Retry-After</code> (or reset time).</p>
<h3 id="trigger-cursors">Trigger cursors</h3>
<p>A trigger returns new events <strong>and</strong> a new cursor, stored in <code>areas.trigger_state</code>:</p>
<table>
<thead>
<tr>
<th>Trigger</th>
<th>Cursor</th>
<th>Event key</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>timer.every_x_minutes</code></td>
<td>last tick time</td>
<td><code>tick:&lt;unix time of the tick&gt;</code></td>
</tr>
<tr>
<td><code>github.new_issue</code></td>
<td><code>&#123; etag, last_issue_number &#125;</code></td>
<td><code>issue:&lt;github issue id&gt;</code> (pull requests filtered out)</td>
</tr>
<tr>
<td><code>timer.every_day_at</code></td>
<td>unix time of the last occurrence (the first poll stores it and fires nothing)</td>
<td>unix time of the occurrence</td>
</tr>
<tr>
<td><code>github.new_pull_request</code></td>
<td>highest pull request id seen (the first poll stores it and fires nothing)</td>
<td>the GitHub pull request id</td>
</tr>
<tr>
<td><code>gmail.new_message</code></td>
<td><code>&#123; newest receive time, ids seen at that time &#125;</code></td>
<td>the Gmail message id</td>
</tr>
</tbody>
</table>
<p>The cursor is the efficiency mechanism; <code>seen_events</code> is the correctness mechanism. If a cursor bug returns an old issue again, the unique key still stops it.</p>
<h3
  id="two-backgroundservices-the-database-as-the-queue"
>Two BackgroundServices, the database as the queue</h3>
<pre class="language-mermaid">{@html `<code class="language-mermaid">flowchart LR
    subgraph HookScheduler[&quot;HookScheduler (BackgroundService, tick 5 s)&quot;]
        A[&quot;SELECT areas WHERE enabled&lt;br/&gt;AND next_poll_at is due&lt;br/&gt;LIMIT 20 FOR UPDATE SKIP LOCKED&quot;] --&gt; B[&quot;trigger.PollAsync(params, cursor)&quot;]
        B --&gt; C[&quot;BEGIN&lt;br/&gt;INSERT seen_events ON CONFLICT DO NOTHING&lt;br/&gt;if inserted: INSERT runs (queued)&lt;br/&gt;UPDATE trigger_state, next_poll_at&lt;br/&gt;COMMIT&quot;]
    end
    C -- &quot;in-memory Channel wake-up (optional)&quot; --&gt; D
    subgraph RunWorker[&quot;RunWorker (BackgroundService, N parallel)&quot;]
        D[&quot;Claim: UPDATE runs SET status = running&lt;br/&gt;WHERE status = queued&lt;br/&gt;OR (status = waiting_retry AND next_attempt_at is due)&lt;br/&gt;FOR UPDATE SKIP LOCKED&quot;] --&gt; E[&quot;RunExecutor walks the nodes&quot;]
    end</code>`}</pre>
<ul>
<li>The <strong>database is the queue</strong>: a queued run survives a restart. ENG-RETRY says <em>retries do not require a broker</em>: we have none.</li>
<li>An in-memory <code>Channel&lt;Guid&gt;</code> only wakes the worker immediately when a run is created; if the process restarts, the worker finds the run by polling the table every 2 s anyway.</li>
<li>A per-call timeout (config <code>Engine:NodeTimeoutSeconds = 15</code>) bounds every third-party call, so one slow API cannot block the worker forever.</li>
<li>Worker parallelism is configuration (<code>Engine:MaxParallelRuns = 4</code>).</li>
</ul>
<h3 id="executing-one-run">Executing one run</h3>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token comment">// RunExecutor, simplified</span>
<span class="token keyword">foreach</span> <span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">var</span></span> node <span class="token keyword">in</span> definition<span class="token punctuation">.</span><span class="token function">PathFor</span><span class="token punctuation">(</span>branch<span class="token punctuation">)</span><span class="token punctuation">)</span>          <span class="token comment">// trigger output already in context</span>
<span class="token punctuation">&#123;</span>
    <span class="token class-name"><span class="token keyword">var</span></span> step <span class="token operator">=</span> <span class="token keyword">await</span> steps<span class="token punctuation">.</span><span class="token function">GetOrCreate</span><span class="token punctuation">(</span>run<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> node<span class="token punctuation">.</span>Id<span class="token punctuation">)</span><span class="token punctuation">;</span>  <span class="token comment">// unique (run_id, node_id)</span>
    <span class="token keyword">if</span> <span class="token punctuation">(</span>step<span class="token punctuation">.</span>Status <span class="token operator">==</span> StepStatus<span class="token punctuation">.</span>Succeeded<span class="token punctuation">)</span>              <span class="token comment">// retry or replay: never redo</span>
    <span class="token punctuation">&#123;</span>
        context<span class="token punctuation">.</span><span class="token function">Publish</span><span class="token punctuation">(</span>node<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> step<span class="token punctuation">.</span>Output<span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">continue</span><span class="token punctuation">;</span>
    <span class="token punctuation">&#125;</span>
    <span class="token class-name"><span class="token keyword">var</span></span> input <span class="token operator">=</span> templates<span class="token punctuation">.</span><span class="token function">Resolve</span><span class="token punctuation">(</span>node<span class="token punctuation">.</span>Params<span class="token punctuation">,</span> context<span class="token punctuation">)</span><span class="token punctuation">;</span>  <span class="token comment">// data only, deterministic</span>
    <span class="token keyword">try</span>
    <span class="token punctuation">&#123;</span>
        <span class="token class-name"><span class="token keyword">var</span></span> output <span class="token operator">=</span> <span class="token keyword">await</span> registry<span class="token punctuation">.</span><span class="token function">Reaction</span><span class="token punctuation">(</span>node<span class="token punctuation">.</span>Type<span class="token punctuation">)</span>
            <span class="token punctuation">.</span><span class="token function">ExecuteAsync</span><span class="token punctuation">(</span><span class="token keyword">new</span> <span class="token constructor-invocation class-name">ReactionContext</span><span class="token punctuation">(</span>run<span class="token punctuation">.</span>UserId<span class="token punctuation">,</span> <span class="token interpolation-string"><span class="token string">$"</span><span class="token interpolation"><span class="token punctuation">&#123;</span><span class="token expression language-csharp">run<span class="token punctuation">.</span>Id</span><span class="token punctuation">&#125;</span></span><span class="token string">:</span><span class="token interpolation"><span class="token punctuation">&#123;</span><span class="token expression language-csharp">node<span class="token punctuation">.</span>Id</span><span class="token punctuation">&#125;</span></span><span class="token string">"</span></span><span class="token punctuation">,</span> input<span class="token punctuation">,</span> connections<span class="token punctuation">)</span><span class="token punctuation">,</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">await</span> steps<span class="token punctuation">.</span><span class="token function">MarkSucceeded</span><span class="token punctuation">(</span>step<span class="token punctuation">,</span> input<span class="token punctuation">,</span> output<span class="token punctuation">)</span><span class="token punctuation">;</span>
        context<span class="token punctuation">.</span><span class="token function">Publish</span><span class="token punctuation">(</span>node<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> output<span class="token punctuation">)</span><span class="token punctuation">;</span>
    <span class="token punctuation">&#125;</span>
    <span class="token keyword">catch</span> <span class="token punctuation">(</span><span class="token class-name">Exception</span> ex<span class="token punctuation">)</span>
    <span class="token punctuation">&#123;</span>
        <span class="token class-name"><span class="token keyword">var</span></span> kind <span class="token operator">=</span> errors<span class="token punctuation">.</span><span class="token function">Classify</span><span class="token punctuation">(</span>ex<span class="token punctuation">)</span><span class="token punctuation">;</span>                   <span class="token comment">// Transient, Permanent, Unknown</span>
        <span class="token keyword">await</span> steps<span class="token punctuation">.</span><span class="token function">MarkFailed</span><span class="token punctuation">(</span>step<span class="token punctuation">,</span> input<span class="token punctuation">,</span> ex<span class="token punctuation">,</span> kind<span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">await</span> runs<span class="token punctuation">.</span><span class="token function">ScheduleRetryOrDeadLetter</span><span class="token punctuation">(</span>run<span class="token punctuation">,</span> kind<span class="token punctuation">,</span> retryPolicy<span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">return</span><span class="token punctuation">;</span>                                           <span class="token comment">// stop: later nodes do not run</span>
    <span class="token punctuation">&#125;</span>
<span class="token punctuation">&#125;</span>
<span class="token keyword">await</span> runs<span class="token punctuation">.</span><span class="token function">MarkSucceeded</span><span class="token punctuation">(</span>run<span class="token punctuation">)</span><span class="token punctuation">;</span></code>`}</pre>
<h3 id="failure-semantics">Failure semantics</h3>
<table>
<thead>
<tr>
<th>What happens</th>
<th>Classified as</th>
<th>Engine behaviour</th>
</tr>
</thead>
<tbody>
<tr>
<td>Network error before sending, DNS, connection refused</td>
<td>Transient</td>
<td>Retry</td>
</tr>
<tr>
<td>HTTP 5xx, 408</td>
<td>Transient</td>
<td>Retry</td>
</tr>
<tr>
<td>HTTP 429</td>
<td>Transient</td>
<td>Retry no earlier than <code>Retry-After</code> (counts as an attempt)</td>
</tr>
<tr>
<td>HTTP 400/404/422, invalid params, <code>missing_value</code></td>
<td>Permanent</td>
<td>Dead letter immediately</td>
</tr>
<tr>
<td>401 and token refresh fails (<code>invalid_grant</code>)</td>
<td>Permanent</td>
<td>Dead letter, connection marked <code>needs_reconnect</code>, UI shows “Reconnect GitHub”</td>
</tr>
<tr>
<td>Timeout <strong>after</strong> the request was sent</td>
<td>Unknown outcome</td>
<td>If the reaction implements <code>IIdempotentReaction</code>: ask it, then skip or retry. Otherwise dead letter: we refuse to risk a second email</td>
</tr>
</tbody>
</table>
<ul>
<li><strong>Retry policy (configuration, stated before the evaluator provokes a failure):</strong> <code>Engine:Retry:MaxAttempts = 4</code>, <code>BaseDelaySeconds = 5</code>, <code>Factor = 3</code>, jitter ±20% -> waits of about 5 s, 15 s, 45 s. The run goes to <code>waiting_retry</code> with <code>next_attempt_at</code>; the worker thread is free meanwhile (no <code>Thread.Sleep</code>).</li>
<li><strong>A failed step stops the run.</strong> Earlier successful steps are <strong>not</strong> rolled back (we cannot “unsend” a Discord message); this is documented and visible in the run history.</li>
<li><strong>Dead letter store</strong> = runs with status <code>dead_letter</code> + their steps (input, error). A poll and a reaction are retried the same way: a transient error waits for the next attempt, and the run is dead-lettered after the last one. A <strong>permanent</strong> reaction error (revoked token, invalid parameters) ends the run <code>failed</code> at once, since waiting would not change the answer; a failed run is replayable too. <code>GET /areas/&#123;id&#125;/dead-letters</code> lists them, <code>GET /areas/&#123;id&#125;/runs/&#123;runId&#125;</code> reads one with its failed step and its <code>errorCode</code>, and <code>POST /areas/&#123;id&#125;/runs/&#123;runId&#125;/replay</code> puts <strong>the same run</strong> back to <code>queued</code> (<code>202</code>; <code>409</code> with the code <code>run_not_dead_letter</code> when the run is neither <code>dead_letter</code> nor <code>failed</code>, <code>404</code> when it is not one of the user's). The replay removes the steps that did not succeed, so the worker counts a full set of attempts again, and every reaction it reaches gets the idempotency key <code>&#123;runId&#125;:&#123;nodeId&#125;</code> the run always had. A run whose trigger had already acted <strong>resumes</strong>: it reads the event stored on the run (<code>runs.trigger_output</code>), never polls again, skips the steps that succeeded and starts at the step that failed. A run that never got past its poll polls again, through <code>seen_events</code> like any other: an event a later run already acted on is not acted on again, and the replay of a scheduled run that finds nothing new is removed (a manual run stays). Demo: point a Discord reaction at a deleted webhook (or cut the network), watch the attempts in the history, fix it, replay: the reactions that had succeeded are not sent again.</li>
<li><strong>Unknown outcome, the honest part.</strong> Few APIs accept an idempotency key (GitHub, Discord webhooks and Gmail do not). So reactions can implement:</li>
</ul>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token keyword">public</span> <span class="token keyword">interface</span> <span class="token class-name">IIdempotentReaction</span>
<span class="token punctuation">&#123;</span>
    <span class="token comment">// Return the previous output if an effect with this key already exists, else null.</span>
    <span class="token return-type class-name">Task<span class="token punctuation">&lt;</span>JsonObject<span class="token punctuation">?</span><span class="token punctuation">></span></span> <span class="token function">FindPreviousEffectAsync</span><span class="token punctuation">(</span><span class="token class-name">ReactionContext</span> ctx<span class="token punctuation">,</span> <span class="token class-name">CancellationToken</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<ul>
<li><code>gmail.send_mail</code> (planned, not registered yet) sets <code>Message-ID: &lt;&#123;runId&#125;.&#123;nodeId&#125;@area&gt;</code> and searches <code>rfc822msgid:</code> in Sent before retrying.</li>
<li><code>github.create_issue</code> (planned, not registered yet) writes <code>&lt;!-- area:&#123;key&#125; --&gt;</code> in the body and searches for it.</li>
<li><code>discord.send_webhook_message</code> cannot check: on unknown outcome it is dead-lettered, a human decides to replay.</li>
</ul>
<p>How retry, persistence and idempotency depend on each other (an ENG-RETRY criterion): retries are only safe because step results are <strong>persisted before</strong> moving on, and replays are only safe because succeeded steps are <strong>skipped by their persisted status</strong> and the remaining step reuses a <strong>persisted, deterministic</strong> idempotency key.</p>
<h3 id="run-lifecycle">Run lifecycle</h3>
<pre class="language-mermaid">{@html `<code class="language-mermaid">stateDiagram-v2
    [*] --&gt; queued: event accepted (seen_events insert)
    queued --&gt; running: worker claims
    running --&gt; succeeded: all nodes of the path done
    running --&gt; waiting_retry: transient error, attempts left
    waiting_retry --&gt; running: next_attempt_at reached (resumes at the failed step)
    running --&gt; dead_letter: poll error or transient reaction error on the last attempt, permanent poll error
    running --&gt; failed: permanent reaction or condition error
    dead_letter --&gt; queued: user replays (same run, failed steps removed)
    failed --&gt; queued: user replays (same run, failed steps removed)
    succeeded --&gt; [*]</code>`}</pre>
<p>While its reactions execute, a run is <code>running</code> with a 10-minute lease in <code>next_attempt_at</code>. If the process dies meanwhile, the run is taken again when the lease ends and resumes after the steps it had recorded; the step that was in flight runs again with the same idempotency key.</p>
<h3
  id="why-this-is-realistic-for-4-students"
>Why this is realistic for 4 students</h3>
<p>Two <code>BackgroundService</code> classes, SQL with <code>SKIP LOCKED</code>, one retry policy class, no broker, no Hangfire/Quartz to learn. Everything is testable with a fake node that fails N times and a real PostgreSQL in Testcontainers.</p>
<hr>
<h2 id="8-aboutjson">8. about.json</h2>
<h3 id="what-the-subject-requires">What the requirements impose</h3>
<p>The requirements do <strong>not</strong> impose a format: <em>“the application server exposes a machine-readable description of the Services, Actions and REActions … enough information for clients to discover their identifiers, descriptions and parameters … The exact schema is part of the group’s modelling work. It must be documented, versionable and consistent with what the clients actually offer.”</em> ENG-EXT adds that a new action/reaction must appear in <code>about.json</code> <em>“without a second hard-coded catalogue nor a change to the payload shape”</em>.</p>
<h3 id="our-format">Our format</h3>
<p>We keep the historical AREA shape (<code>client.host</code>, <code>server.current_time</code>, <code>server.services[].actions[]/reactions[]</code> with <code>name</code> + <code>description</code>, already served by our <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/api/Program.cs"
>API exploration</a>) and <strong>extend</strong> it with what our builder needs:</p>
<table>
<thead>
<tr>
<th>Field</th>
<th>Why</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>server.about_version</code></td>
<td>Versionable (a requirement). Additive changes keep the version; breaking ones bump it.</td>
</tr>
<tr>
<td><code>services[].auth</code></td>
<td><code>none</code>, <code>oauth2</code>, <code>webhook_url</code>: the client knows which “Connect” button to show</td>
</tr>
<tr>
<td><code>actions[].type</code> / <code>reactions[].type</code></td>
<td>Stable id used in workflow definitions (<code>github.new_issue</code>). <code>name</code> stays the short name.</td>
</tr>
<tr>
<td><code>params</code></td>
<td>JSON Schema of the parameters, generated from the C# record. The builder renders the form from it.</td>
</tr>
<tr>
<td><code>outputs</code></td>
<td>Keys published by the node: the variable picker uses them, the server validates references against them.</td>
</tr>
<tr>
<td><code>default_poll_interval_seconds</code></td>
<td>Shown in the UI (“checked every 30 s”)</td>
</tr>
<tr>
<td><code>server.conditions</code></td>
<td>Operators of the condition node (planned, not served yet: the current document has no <code>conditions</code> member)</td>
</tr>
</tbody>
</table>
<p>Excerpt of what <code>GET /about.json</code> serves (the server also lists <code>timer</code>, <code>discord</code> and <code>ntfy</code>; the exploration’s full file: <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/about.json"
><code>explorations/area-format/about.json</code></a>):</p>
<pre class="language-json">{@html `<code class="language-json"><span class="token punctuation">&#123;</span>
  <span class="token property">"client"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"host"</span><span class="token operator">:</span> <span class="token string">"172.18.0.1"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
  <span class="token property">"server"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
    <span class="token property">"current_time"</span><span class="token operator">:</span> <span class="token number">1796119200</span><span class="token punctuation">,</span>
    <span class="token property">"about_version"</span><span class="token operator">:</span> <span class="token number">1</span><span class="token punctuation">,</span>
    <span class="token property">"services"</span><span class="token operator">:</span> <span class="token punctuation">[</span>
      <span class="token punctuation">&#123;</span>
        <span class="token property">"name"</span><span class="token operator">:</span> <span class="token string">"github"</span><span class="token punctuation">,</span>
        <span class="token property">"display_name"</span><span class="token operator">:</span> <span class="token string">"GitHub"</span><span class="token punctuation">,</span>
        <span class="token property">"auth"</span><span class="token operator">:</span> <span class="token string">"oauth2"</span><span class="token punctuation">,</span>
        <span class="token property">"actions"</span><span class="token operator">:</span> <span class="token punctuation">[</span>
          <span class="token punctuation">&#123;</span>
            <span class="token property">"name"</span><span class="token operator">:</span> <span class="token string">"new_issue"</span><span class="token punctuation">,</span>
            <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"github.new_issue"</span><span class="token punctuation">,</span>
            <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Fires when an issue is opened in a repository."</span><span class="token punctuation">,</span>
            <span class="token property">"default_poll_interval_seconds"</span><span class="token operator">:</span> <span class="token number">60</span><span class="token punctuation">,</span>
            <span class="token property">"params"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
              <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"object"</span><span class="token punctuation">,</span>
              <span class="token property">"properties"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span>
                <span class="token property">"owner"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Owner of the repository (user or organisation)"</span><span class="token punctuation">,</span> <span class="token property">"pattern"</span><span class="token operator">:</span> <span class="token string">"..."</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
                <span class="token property">"repo"</span><span class="token operator">:</span> <span class="token punctuation">&#123;</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Name of the repository"</span><span class="token punctuation">,</span> <span class="token property">"pattern"</span><span class="token operator">:</span> <span class="token string">"..."</span> <span class="token punctuation">&#125;</span>
              <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
              <span class="token property">"required"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token string">"owner"</span><span class="token punctuation">,</span> <span class="token string">"repo"</span><span class="token punctuation">]</span>
            <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
            <span class="token property">"outputs"</span><span class="token operator">:</span> <span class="token punctuation">[</span>
              <span class="token punctuation">&#123;</span> <span class="token property">"key"</span><span class="token operator">:</span> <span class="token string">"number"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"integer"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Issue number in the repository"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
              <span class="token punctuation">&#123;</span> <span class="token property">"key"</span><span class="token operator">:</span> <span class="token string">"title"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Title of the issue"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
              <span class="token punctuation">&#123;</span> <span class="token property">"key"</span><span class="token operator">:</span> <span class="token string">"url"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Web address of the issue"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
              <span class="token punctuation">&#123;</span> <span class="token property">"key"</span><span class="token operator">:</span> <span class="token string">"author"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"string"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Login of the user who opened the issue"</span> <span class="token punctuation">&#125;</span><span class="token punctuation">,</span>
              <span class="token punctuation">&#123;</span> <span class="token property">"key"</span><span class="token operator">:</span> <span class="token string">"labels"</span><span class="token punctuation">,</span> <span class="token property">"type"</span><span class="token operator">:</span> <span class="token string">"array&lt;string>"</span><span class="token punctuation">,</span> <span class="token property">"description"</span><span class="token operator">:</span> <span class="token string">"Names of the labels on the issue"</span> <span class="token punctuation">&#125;</span>
            <span class="token punctuation">]</span>
          <span class="token punctuation">&#125;</span>
        <span class="token punctuation">]</span><span class="token punctuation">,</span>
        <span class="token property">"reactions"</span><span class="token operator">:</span> <span class="token punctuation">[</span><span class="token punctuation">]</span>
      <span class="token punctuation">&#125;</span>
    <span class="token punctuation">]</span>
  <span class="token punctuation">&#125;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<h3 id="how-it-is-generated">How it is generated</h3>
<pre class="language-csharp">{@html `<code class="language-csharp">app<span class="token punctuation">.</span><span class="token function">MapGet</span><span class="token punctuation">(</span><span class="token string">"/about.json"</span><span class="token punctuation">,</span> <span class="token punctuation">(</span><span class="token class-name">HttpContext</span> http<span class="token punctuation">,</span> <span class="token class-name">INodeRegistry</span> registry<span class="token punctuation">,</span> <span class="token class-name">TimeProvider</span> clock<span class="token punctuation">)</span> <span class="token operator">=></span> <span class="token keyword">new</span> <span class="token constructor-invocation class-name">AboutDocument</span><span class="token punctuation">(</span>
    <span class="token named-parameter punctuation">Client</span><span class="token punctuation">:</span> <span class="token keyword">new</span><span class="token punctuation">(</span>http<span class="token punctuation">.</span>Connection<span class="token punctuation">.</span>RemoteIpAddress<span class="token punctuation">?.</span><span class="token function">MapToIPv4</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">ToString</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">,</span>
    <span class="token named-parameter punctuation">Server</span><span class="token punctuation">:</span> <span class="token keyword">new</span><span class="token punctuation">(</span>
        <span class="token named-parameter punctuation">CurrentTime</span><span class="token punctuation">:</span> clock<span class="token punctuation">.</span><span class="token function">GetUtcNow</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">ToUnixTimeSeconds</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">,</span>
        <span class="token named-parameter punctuation">AboutVersion</span><span class="token punctuation">:</span> <span class="token number">1</span><span class="token punctuation">,</span>
        <span class="token named-parameter punctuation">Services</span><span class="token punctuation">:</span> registry<span class="token punctuation">.</span>Services<span class="token punctuation">.</span><span class="token function">Select</span><span class="token punctuation">(</span>s <span class="token operator">=></span> <span class="token keyword">new</span> <span class="token constructor-invocation class-name">ServiceDoc</span><span class="token punctuation">(</span>
            s<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> s<span class="token punctuation">.</span>DisplayName<span class="token punctuation">,</span> s<span class="token punctuation">.</span>Auth<span class="token punctuation">,</span>
            <span class="token named-parameter punctuation">Actions</span><span class="token punctuation">:</span>   registry<span class="token punctuation">.</span><span class="token function">NodesOf</span><span class="token punctuation">(</span>s<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> NodeKind<span class="token punctuation">.</span>Trigger<span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">Select</span><span class="token punctuation">(</span>NodeDoc<span class="token punctuation">.</span>From<span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">ToList</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">,</span>
            <span class="token named-parameter punctuation">Reactions</span><span class="token punctuation">:</span> registry<span class="token punctuation">.</span><span class="token function">NodesOf</span><span class="token punctuation">(</span>s<span class="token punctuation">.</span>Id<span class="token punctuation">,</span> NodeKind<span class="token punctuation">.</span>Reaction<span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">Select</span><span class="token punctuation">(</span>NodeDoc<span class="token punctuation">.</span>From<span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">ToList</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">ToList</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">)</span>
   <span class="token punctuation">.</span><span class="token function">WithTags</span><span class="token punctuation">(</span><span class="token string">"Catalog"</span><span class="token punctuation">)</span><span class="token punctuation">.</span><span class="token function">AllowAnonymous</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token comment">// NodeDoc.From: params = JsonSchemaExporter.GetJsonSchemaAsNode(jsonOptions, node.ParametersType, exporterOptions)</span>
<span class="token comment">//               outputs = public properties of node.OutputType (name in snake_case, JSON type, [Description])</span></code>`}</pre>
<p>A CI test snapshots <code>about.json</code> (Verify-style approval test): any change to the catalogue is visible in the pull request diff, and a test checks that every node has a description, a params schema and at least one output.</p>
<hr>
<h2
  id="9-adding-a-new-service-step-by-step"
>9. Adding a new service, step by step</h2>
<p>Example: a tiny <strong>ntfy</strong> service (push notifications to a phone, no account needed) with one reaction. This is also the kind of trivial node we can add live during the defense (ENG-EXT criterion).</p>
<p><strong>1. Create the project</strong> (references <code>Area.Abstractions</code> only):</p>
<pre class="language-bash">{@html `<code class="language-bash"><span class="token builtin class-name">cd</span> src/server/src
dotnet new classlib <span class="token parameter variable">-n</span> Area.Connectors.Ntfy
dotnet <span class="token function">add</span> Area.Connectors.Ntfy reference Area.Abstractions
dotnet sln <span class="token punctuation">..</span>/Area.sln <span class="token function">add</span> Area.Connectors.Ntfy</code>`}</pre>
<p><strong>2. Write the node</strong> (<code>SendNotificationReaction.cs</code>):</p>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token keyword">using</span> <span class="token namespace">System<span class="token punctuation">.</span>ComponentModel</span><span class="token punctuation">;</span>
<span class="token keyword">using</span> <span class="token namespace">System<span class="token punctuation">.</span>ComponentModel<span class="token punctuation">.</span>DataAnnotations</span><span class="token punctuation">;</span>
<span class="token keyword">using</span> <span class="token namespace">Area<span class="token punctuation">.</span>Abstractions</span><span class="token punctuation">;</span>

<span class="token keyword">namespace</span> <span class="token namespace">Area<span class="token punctuation">.</span>Connectors<span class="token punctuation">.</span>Ntfy</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">SendNotificationParams</span><span class="token punctuation">(</span>
    <span class="token punctuation">[</span><span class="token attribute"><span class="token target keyword">property</span><span class="token punctuation">:</span> <span class="token class-name">Required</span><span class="token punctuation">,</span> <span class="token class-name">RegularExpression</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"^[A-Za-z0-9_-]&#123;1,64&#125;$"</span><span class="token punctuation">)</span></span><span class="token punctuation">,</span> <span class="token class-name">Description</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"ntfy topic name"</span><span class="token punctuation">)</span></span></span><span class="token punctuation">]</span> <span class="token class-name"><span class="token keyword">string</span></span> Topic<span class="token punctuation">,</span>
    <span class="token punctuation">[</span><span class="token attribute"><span class="token target keyword">property</span><span class="token punctuation">:</span> <span class="token class-name">Required</span><span class="token punctuation">,</span> <span class="token class-name">StringLength</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token number">4096</span><span class="token punctuation">)</span></span><span class="token punctuation">,</span> <span class="token class-name">Description</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"Notification text, accepts &#123;&#123; references &#125;&#125;"</span><span class="token punctuation">)</span></span></span><span class="token punctuation">]</span> <span class="token class-name"><span class="token keyword">string</span></span> Message<span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">SendNotificationOutput</span><span class="token punctuation">(</span>
    <span class="token punctuation">[</span><span class="token attribute"><span class="token target keyword">property</span><span class="token punctuation">:</span> <span class="token class-name">Description</span><span class="token attribute-arguments"><span class="token punctuation">(</span><span class="token string">"Id of the notification"</span><span class="token punctuation">)</span></span></span><span class="token punctuation">]</span> <span class="token class-name"><span class="token keyword">string</span></span> NotificationId<span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">class</span> <span class="token class-name">SendNotificationReaction</span><span class="token punctuation">(</span><span class="token class-name">IHttpClientFactory</span> http<span class="token punctuation">)</span>
    <span class="token punctuation">:</span> Reaction<span class="token operator">&lt;</span>SendNotificationParams<span class="token punctuation">,</span> SendNotificationOutput<span class="token operator">></span>
<span class="token punctuation">&#123;</span>
    <span class="token keyword">public</span> <span class="token keyword">override</span> <span class="token return-type class-name"><span class="token keyword">string</span></span> Type <span class="token operator">=></span> <span class="token string">"ntfy.send_notification"</span><span class="token punctuation">;</span>
    <span class="token keyword">public</span> <span class="token keyword">override</span> <span class="token return-type class-name"><span class="token keyword">string</span></span> Description <span class="token operator">=></span> <span class="token string">"Sends a push notification to an ntfy topic."</span><span class="token punctuation">;</span>

    <span class="token keyword">protected</span> <span class="token keyword">override</span> <span class="token keyword">async</span> <span class="token return-type class-name">Task<span class="token punctuation">&lt;</span>SendNotificationOutput<span class="token punctuation">></span></span> <span class="token function">ExecuteAsync</span><span class="token punctuation">(</span>
        <span class="token class-name">SendNotificationParams</span> p<span class="token punctuation">,</span> <span class="token class-name">ReactionContext</span> ctx<span class="token punctuation">,</span> <span class="token class-name">CancellationToken</span> ct<span class="token punctuation">)</span>
    <span class="token punctuation">&#123;</span>
        <span class="token class-name"><span class="token keyword">var</span></span> client <span class="token operator">=</span> http<span class="token punctuation">.</span><span class="token function">CreateClient</span><span class="token punctuation">(</span><span class="token string">"ntfy"</span><span class="token punctuation">)</span><span class="token punctuation">;</span>                       <span class="token comment">// BaseAddress https://ntfy.sh/ (fixed host: no SSRF)</span>
        <span class="token keyword">using</span> <span class="token class-name"><span class="token keyword">var</span></span> response <span class="token operator">=</span> <span class="token keyword">await</span> client<span class="token punctuation">.</span><span class="token function">PostAsync</span><span class="token punctuation">(</span>p<span class="token punctuation">.</span>Topic<span class="token punctuation">,</span> <span class="token keyword">new</span> <span class="token constructor-invocation class-name">StringContent</span><span class="token punctuation">(</span>p<span class="token punctuation">.</span>Message<span class="token punctuation">)</span><span class="token punctuation">,</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span>
        response<span class="token punctuation">.</span><span class="token function">EnsureSuccessStatusCode</span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">;</span>                           <span class="token comment">// 5xx -> Transient, 4xx -> Permanent (ErrorClassifier)</span>
        <span class="token class-name"><span class="token keyword">var</span></span> body <span class="token operator">=</span> <span class="token keyword">await</span> response<span class="token punctuation">.</span>Content<span class="token punctuation">.</span><span class="token generic-method"><span class="token function">ReadFromJsonAsync</span><span class="token generic class-name"><span class="token punctuation">&lt;</span>NtfyResponse<span class="token punctuation">></span></span></span><span class="token punctuation">(</span>ct<span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">return</span> <span class="token keyword">new</span> <span class="token constructor-invocation class-name">SendNotificationOutput</span><span class="token punctuation">(</span>body<span class="token operator">!</span><span class="token punctuation">.</span>Id<span class="token punctuation">)</span><span class="token punctuation">;</span>
    <span class="token punctuation">&#125;</span>

    <span class="token keyword">private</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">NtfyResponse</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">string</span></span> Id<span class="token punctuation">)</span><span class="token punctuation">;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p><strong>3. Register it</strong> (<code>AddNtfyConnector.cs</code> in <code>src/server/src/Area.Connectors.Ntfy/</code>), the only “wiring” file:</p>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token keyword">public</span> <span class="token keyword">static</span> <span class="token keyword">class</span> <span class="token class-name">NtfyConnector</span>
<span class="token punctuation">&#123;</span>
    <span class="token keyword">public</span> <span class="token keyword">static</span> <span class="token return-type class-name">IServiceCollection</span> <span class="token function">AddNtfyConnector</span><span class="token punctuation">(</span><span class="token keyword">this</span> <span class="token class-name">IServiceCollection</span> services<span class="token punctuation">)</span>
    <span class="token punctuation">&#123;</span>
        services<span class="token punctuation">.</span><span class="token function">AddService</span><span class="token punctuation">(</span><span class="token keyword">new</span> <span class="token constructor-invocation class-name">ServiceInfo</span><span class="token punctuation">(</span><span class="token string">"ntfy"</span><span class="token punctuation">,</span> <span class="token string">"ntfy"</span><span class="token punctuation">,</span> AuthKind<span class="token punctuation">.</span>None<span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">;</span>
        services<span class="token punctuation">.</span><span class="token generic-method"><span class="token function">AddNode</span><span class="token generic class-name"><span class="token punctuation">&lt;</span>SendNotificationReaction<span class="token punctuation">></span></span></span><span class="token punctuation">(</span><span class="token punctuation">)</span><span class="token punctuation">;</span>
        services<span class="token punctuation">.</span><span class="token function">AddHttpClient</span><span class="token punctuation">(</span><span class="token string">"ntfy"</span><span class="token punctuation">,</span> c <span class="token operator">=></span> c<span class="token punctuation">.</span>BaseAddress <span class="token operator">=</span> <span class="token keyword">new</span> <span class="token constructor-invocation class-name">Uri</span><span class="token punctuation">(</span><span class="token string">"https://ntfy.sh/"</span><span class="token punctuation">)</span><span class="token punctuation">)</span><span class="token punctuation">;</span>
        <span class="token keyword">return</span> services<span class="token punctuation">;</span>
    <span class="token punctuation">&#125;</span>
<span class="token punctuation">&#125;</span></code>`}</pre>
<p><strong>4. Add one line</strong> in <code>Area.Api/Program.cs</code>. The shipped ntfy connector also receives the ntfy server address from configuration: <code>builder.Services.AddNtfyConnector(builder.Configuration["NTFY_SERVER"]);</code>
(Adding a node to an <em>existing</em> service skips steps 1 and 4: one new file + one <code>AddNode&lt;T&gt;()</code> line.)</p>
<p><strong>5. Test</strong> (<code>Area.Connectors.Tests</code>): call <code>ExecuteAsync</code> with a fake <code>HttpMessageHandler</code>; the registry test automatically checks the new node has a description, schema and outputs.</p>
<p><strong>6. Check:</strong> <code>docker compose up --build</code>, then <code>curl localhost:8080/about.json | jq '.server.services[] | select(.name=="ntfy")'</code>. The web builder shows it with no client change.</p>
<p>What the engine, the validator, the database and the clients needed: <strong>nothing</strong>. The commit touches only the new project and its registration.</p>
<h3
  id="the-contracts-behind-it-areaabstractions-150-lines"
>The contracts behind it (<code>Area.Abstractions</code>, ~150 lines)</h3>
<pre class="language-csharp">{@html `<code class="language-csharp"><span class="token keyword">public</span> <span class="token keyword">enum</span> <span class="token class-name">NodeKind</span> <span class="token punctuation">&#123;</span> Trigger<span class="token punctuation">,</span> Reaction <span class="token punctuation">&#125;</span>
<span class="token keyword">public</span> <span class="token keyword">enum</span> <span class="token class-name">AuthKind</span> <span class="token punctuation">&#123;</span> None<span class="token punctuation">,</span> OAuth2<span class="token punctuation">,</span> WebhookUrl <span class="token punctuation">&#125;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">ServiceInfo</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">string</span></span> Id<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span></span> DisplayName<span class="token punctuation">,</span> <span class="token class-name">AuthKind</span> Auth<span class="token punctuation">,</span>
    <span class="token class-name"><span class="token keyword">string</span><span class="token punctuation">[</span><span class="token punctuation">]</span><span class="token punctuation">?</span></span> Scopes <span class="token operator">=</span> <span class="token keyword">null</span><span class="token punctuation">,</span> <span class="token class-name">OAuth2Endpoints<span class="token punctuation">?</span></span> OAuth2 <span class="token operator">=</span> <span class="token keyword">null</span><span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token comment">/// Common contract: description + validation. Engine-agnostic.</span>
<span class="token keyword">public</span> <span class="token keyword">interface</span> <span class="token class-name">INodeType</span>
<span class="token punctuation">&#123;</span>
    <span class="token return-type class-name"><span class="token keyword">string</span></span> Type <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>               <span class="token comment">// "&lt;service>.&lt;name>", stable, never renamed</span>
    <span class="token return-type class-name"><span class="token keyword">string</span></span> ServiceId <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>          <span class="token comment">// prefix of Type</span>
    <span class="token return-type class-name">NodeKind</span> Kind <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>
    <span class="token return-type class-name"><span class="token keyword">string</span></span> Description <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>
    <span class="token return-type class-name">Type</span> ParametersType <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>       <span class="token comment">// record -> JSON Schema in about.json</span>
    <span class="token return-type class-name">Type</span> OutputType <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>           <span class="token comment">// record -> declared output keys</span>
    <span class="token return-type class-name">IReadOnlyList<span class="token punctuation">&lt;</span>ValidationError<span class="token punctuation">></span></span> <span class="token function">Validate</span><span class="token punctuation">(</span><span class="token class-name">JsonElement</span> parameters<span class="token punctuation">)</span><span class="token punctuation">;</span>   <span class="token comment">// save time</span>
<span class="token punctuation">&#125;</span>

<span class="token keyword">public</span> <span class="token keyword">interface</span> <span class="token class-name">ITriggerNode</span> <span class="token punctuation">:</span> <span class="token type-list"><span class="token class-name">INodeType</span></span>
<span class="token punctuation">&#123;</span>
    <span class="token return-type class-name">TimeSpan</span> DefaultPollInterval <span class="token punctuation">&#123;</span> <span class="token keyword">get</span><span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>
    <span class="token return-type class-name">Task<span class="token punctuation">&lt;</span>PollResult<span class="token punctuation">></span></span> <span class="token function">PollAsync</span><span class="token punctuation">(</span><span class="token class-name">TriggerContext</span> ctx<span class="token punctuation">,</span> <span class="token class-name">CancellationToken</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span>   <span class="token comment">// hook time</span>
<span class="token punctuation">&#125;</span>

<span class="token keyword">public</span> <span class="token keyword">interface</span> <span class="token class-name">IReactionNode</span> <span class="token punctuation">:</span> <span class="token type-list"><span class="token class-name">INodeType</span></span>
<span class="token punctuation">&#123;</span>
    <span class="token return-type class-name">Task<span class="token punctuation">&lt;</span>JsonObject<span class="token punctuation">></span></span> <span class="token function">ExecuteAsync</span><span class="token punctuation">(</span><span class="token class-name">ReactionContext</span> ctx<span class="token punctuation">,</span> <span class="token class-name">CancellationToken</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span> <span class="token comment">// run time</span>
<span class="token punctuation">&#125;</span>

<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">TriggerContext</span><span class="token punctuation">(</span><span class="token class-name">Guid</span> AreaId<span class="token punctuation">,</span> <span class="token class-name">Guid</span> UserId<span class="token punctuation">,</span> <span class="token class-name">JsonElement</span> Parameters<span class="token punctuation">,</span>
    <span class="token class-name">JsonElement<span class="token punctuation">?</span></span> Cursor<span class="token punctuation">,</span> <span class="token class-name">IConnectionAccessor</span> Connection<span class="token punctuation">)</span><span class="token punctuation">;</span>
<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">PollResult</span><span class="token punctuation">(</span><span class="token class-name">IReadOnlyList<span class="token punctuation">&lt;</span>TriggerEvent<span class="token punctuation">></span></span> Events<span class="token punctuation">,</span> <span class="token class-name">JsonElement<span class="token punctuation">?</span></span> NextCursor<span class="token punctuation">)</span><span class="token punctuation">;</span>
<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">TriggerEvent</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">string</span></span> Key<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">object</span></span> Output<span class="token punctuation">)</span><span class="token punctuation">;</span>   <span class="token comment">// Key used for dedup</span>
<span class="token keyword">public</span> <span class="token keyword">sealed</span> <span class="token keyword">record</span> <span class="token class-name">ReactionContext</span><span class="token punctuation">(</span><span class="token class-name">Guid</span> UserId<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span></span> IdempotencyKey<span class="token punctuation">,</span>
    <span class="token class-name">JsonElement</span> Parameters<span class="token punctuation">,</span> <span class="token class-name">IConnectionAccessor</span> Connection<span class="token punctuation">)</span><span class="token punctuation">;</span>

<span class="token keyword">public</span> <span class="token keyword">interface</span> <span class="token class-name">IConnectionAccessor</span>           <span class="token comment">// implemented in Infrastructure</span>
<span class="token punctuation">&#123;</span>
    <span class="token return-type class-name">Task<span class="token punctuation">&lt;</span><span class="token keyword">string</span><span class="token punctuation">></span></span> <span class="token function">GetAccessTokenAsync</span><span class="token punctuation">(</span><span class="token class-name">CancellationToken</span> ct<span class="token punctuation">)</span><span class="token punctuation">;</span>    <span class="token comment">// decrypts, refreshes if expired</span>
<span class="token punctuation">&#125;</span>

<span class="token keyword">public</span> <span class="token keyword">class</span> <span class="token class-name">PermanentNodeException</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">string</span></span> code<span class="token punctuation">,</span> <span class="token class-name"><span class="token keyword">string</span></span> message<span class="token punctuation">)</span> <span class="token punctuation">:</span> <span class="token function">Exception</span><span class="token punctuation">(</span>message<span class="token punctuation">)</span> <span class="token punctuation">&#123;</span> <span class="token keyword">public</span> <span class="token return-type class-name"><span class="token keyword">string</span></span> Code <span class="token operator">=></span> code<span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>
<span class="token keyword">public</span> <span class="token keyword">class</span> <span class="token class-name">TransientNodeException</span><span class="token punctuation">(</span><span class="token class-name"><span class="token keyword">string</span></span> message<span class="token punctuation">,</span> <span class="token class-name">TimeSpan<span class="token punctuation">?</span></span> retryAfter <span class="token operator">=</span> <span class="token keyword">null</span><span class="token punctuation">)</span> <span class="token punctuation">:</span> <span class="token function">Exception</span><span class="token punctuation">(</span>message<span class="token punctuation">)</span> <span class="token punctuation">&#123;</span> <span class="token keyword">public</span> <span class="token return-type class-name">TimeSpan<span class="token punctuation">?</span></span> RetryAfter <span class="token operator">=></span> retryAfter<span class="token punctuation">;</span> <span class="token punctuation">&#125;</span>

<span class="token comment">// Typed base classes do the JSON &lt;-> record conversion and the DataAnnotations checks:</span>
<span class="token keyword">public</span> <span class="token keyword">abstract</span> <span class="token keyword">class</span> <span class="token class-name">Reaction<span class="token punctuation">&lt;</span>TParams<span class="token punctuation">,</span> TOutput<span class="token punctuation">></span></span> <span class="token punctuation">:</span> <span class="token type-list"><span class="token class-name">IReactionNode</span></span> <span class="token punctuation">&#123;</span> <span class="token comment">/* ... */</span> <span class="token punctuation">&#125;</span>
<span class="token keyword">public</span> <span class="token keyword">abstract</span> <span class="token keyword">class</span> <span class="token class-name">Trigger<span class="token punctuation">&lt;</span>TParams<span class="token punctuation">,</span> TOutput<span class="token punctuation">></span></span> <span class="token punctuation">:</span> <span class="token type-list"><span class="token class-name">ITriggerNode</span></span> <span class="token punctuation">&#123;</span> <span class="token comment">/* ... */</span> <span class="token punctuation">&#125;</span></code>`}</pre>
<p>At startup, <code>NodeRegistry</code> fails fast if two nodes share a <code>Type</code>, a <code>Type</code> prefix does not match a registered service, or a params/output record cannot produce a schema. A broken connector stops the server at boot, not at 3 a.m.</p>
<hr>
<h2 id="10-api-surface">10. API surface</h2>
<p>All JSON, all described in OpenAPI (<code>/openapi.json</code>, generated at build and no browsable UI served yet), routes at the root with no <code>/api/</code> prefix, validation errors as RFC 9457 problem details (<code>400</code>) whose <code>errors</code>, <code>codes</code> and <code>params</code> members map each field path to its French messages, their stable codes and their values (format in section 5). A CI test compares the served OpenAPI document with the committed one.</p>
<table>
<thead>
<tr>
<th>Area</th>
<th>Method and path</th>
<th>Purpose</th>
</tr>
</thead>
<tbody>
<tr>
<td>Infra</td>
<td><code>GET /health</code></td>
<td>Server and per-dependency status (SYS-HEALTH). One probe per dependency (<code>database</code>, <code>oidc</code>, <code>scheduler</code>), run together, each reported as <code>status</code> and <code>durationMs</code>; the whole answer takes under one second</td>
</tr>
<tr>
<td></td>
<td><code>GET /about.json</code></td>
<td>Catalogue (section 8), public</td>
</tr>
<tr>
<td></td>
<td><code>GET /openapi.json</code></td>
<td>Contract, as JSON only (no browsable UI is served)</td>
</tr>
<tr>
<td>Auth</td>
<td><code>POST /auth/register</code></td>
<td>Email + password, answers <code>201</code> and mails a confirmation link (SMTP from <code>SMTP_*</code>; without it the link is written to the server log). The token is random, kept only as its SHA-256, works once and for 24 h</td>
</tr>
<tr>
<td></td>
<td><code>POST /auth/login</code></td>
<td>Returns <code>&#123; "accessToken", "expiresAt" &#125;</code>: one JWT valid 24 h, no refresh token. <code>403</code> with the code <code>email_not_confirmed</code> while the e-mail is not confirmed (checked after the password, so it reveals nothing to someone without it)</td>
</tr>
<tr>
<td></td>
<td><code>GET /auth/confirm?token=</code></td>
<td>The link of the mail. Confirms the account, then redirects the browser to <code>&#123;PUBLIC_WEB_URL&#125;/login?confirmed=true</code> (<code>false</code> for an unknown, used or expired link). Works from a phone too: the confirmation happens on the server</td>
</tr>
<tr>
<td></td>
<td><code>POST /auth/confirm/resend</code></td>
<td><code>&#123; "email" &#125;</code>: mails a new link to an unconfirmed account. Always <code>202</code>, so it never tells whether an address has an account</td>
</tr>
<tr>
<td></td>
<td><code>GET /me</code></td>
<td>Current user, read from the bearer token</td>
</tr>
<tr>
<td></td>
<td>Planned, not served yet</td>
<td>Refresh / logout</td>
</tr>
<tr>
<td>Connections</td>
<td><code>GET /connections/&#123;serviceId&#125;/start</code></td>
<td>Starts OAuth2 for a service: returns the provider URL to open</td>
</tr>
<tr>
<td></td>
<td><code>GET /connections/callback</code></td>
<td>OAuth2 callback, stores the tokens of the connected account</td>
</tr>
<tr>
<td></td>
<td>Planned, not served yet</td>
<td>Per-user service list with connection status, saving a Discord webhook URL as a connection, disconnect</td>
</tr>
<tr>
<td>Areas</td>
<td><code>GET /areas</code></td>
<td>List: id, name, trigger type, enabled, last update (web + mobile)</td>
</tr>
<tr>
<td></td>
<td><code>POST /areas</code></td>
<td>Create from <code>&#123; name, definition &#125;</code> (validated, <code>400</code> when invalid)</td>
</tr>
<tr>
<td></td>
<td><code>GET /areas/&#123;id&#125;</code>, <code>DELETE /areas/&#123;id&#125;</code></td>
<td>Read / delete</td>
</tr>
<tr>
<td></td>
<td><code>PATCH /areas/&#123;id&#125;</code> <code>&#123; enabled?, name?, definition? &#125;</code></td>
<td>Change only the fields sent: enable / disable (mobile, web), rename or replace the workflow (web builder); validated like <code>POST</code>, <code>400</code> when invalid</td>
</tr>
<tr>
<td></td>
<td>Planned, not served yet</td>
<td>Validate without saving (builder “check” button), replace a whole area (<code>PUT</code>)</td>
</tr>
<tr>
<td>Runs</td>
<td><code>GET /areas/&#123;id&#125;/runs?limit=20</code></td>
<td>Executions of one area, newest first</td>
</tr>
<tr>
<td></td>
<td><code>POST /areas/&#123;id&#125;/runs</code></td>
<td>Queue one execution of the area now (<code>202</code>)</td>
</tr>
<tr>
<td></td>
<td><code>GET /areas/&#123;id&#125;/dead-letters?limit=20</code></td>
<td>The runs of one area that ended in <code>dead_letter</code>, newest first (ENG-RETRY)</td>
</tr>
<tr>
<td></td>
<td><code>GET /areas/&#123;id&#125;/runs/&#123;runId&#125;</code></td>
<td>One run with its steps and the <code>errorCode</code> that ended it</td>
</tr>
<tr>
<td></td>
<td><code>POST /areas/&#123;id&#125;/runs/&#123;runId&#125;/replay</code></td>
<td>Queue a dead-lettered run again as the same run (<code>202</code>), <code>409</code> <code>run_not_dead_letter</code> otherwise
</tr>
<tr>
<td>Hooks (final, optional)</td>
<td>Planned, not served yet</td>
<td>GitHub webhook, HMAC signature verified, feeds the same dedup pipeline</td>
</tr>
</tbody>
</table>
<hr>
<h2
  id="11-mvp-vs-final-and-the-next-defense-demo"
>11. MVP vs final, and the next defense demo</h2>
<h3 id="scope">Scope</h3>
<table>
<thead>
<tr>
<th>Topic</th>
<th>MVP (end of week 4, about 1/3)</th>
<th>Final</th>
</tr>
</thead>
<tbody>
<tr>
<td>Deployment</td>
<td><code>docker compose up</code>: db, server, web (+ <code>.apk</code> if the Flutter build in Docker works, else built outside and documented)</td>
<td>Same + apk always from Compose, CI deploys</td>
</tr>
<tr>
<td>Auth</td>
<td>Register and login (local, one JWT valid 24 h); confirmation and OIDC not served yet</td>
<td>OIDC done, SEC-AUTH (PKCE, rate limits, allow list) on web and mobile</td>
</tr>
<tr>
<td>Services</td>
<td>Timer, GitHub, Discord, ntfy (S = 4)</td>
<td>+ Drive, Calendar (S = 6, 4 with OAuth2)</td>
</tr>
<tr>
<td>Actions / reactions</td>
<td><code>timer.every_x_minutes</code>, <code>github.new_issue</code> / <code>discord.send_webhook_message</code>, <code>github.comment_issue</code>, <code>ntfy.send_notification</code> (A + R = 5), plus the control node <code>core.condition</code></td>
<td>A = 7, R = 5 (A + R = 12)</td>
</tr>
<tr>
<td>Connector model</td>
<td>Code-first registry, <code>about.json</code> generated (ENG-EXT shown)</td>
<td>+ HOWTOCONTRIBUTE.md, live node addition at defense</td>
</tr>
<tr>
<td>Workflow</td>
<td>Trigger + condition + 2 branches, templating with save-time reference check</td>
<td>Workflow with 4+ reactions on one path, node-to-node data (<code>&#123;&#123;archive.file_url&#125;&#125;</code>)</td>
</tr>
<tr>
<td>Hooks</td>
<td>Polling + cursors + <code>seen_events</code> dedup</td>
<td>Optional GitHub webhook on the same pipeline</td>
</tr>
<tr>
<td>Engine</td>
<td>Run history with steps; simple bounded retry</td>
<td>Full ENG-RETRY: classification, unknown-outcome handling, dead letter, replay, config</td>
</tr>
<tr>
<td>Security / systems</td>
<td>Tokens encrypted (SEC-CRYPTO), <code>/health</code> (SYS-HEALTH), dependency scan in CI (SEC-DEPS)</td>
<td>Evidence notes, key rotation, health checks bounded at 1 s</td>
</tr>
<tr>
<td>Web client</td>
<td>Login, services, wizard builder, list + runs, FR/EN on the main flow</td>
<td>Accessibility audit (WCAG AA), polish</td>
</tr>
<tr>
<td>Mobile client</td>
<td>Login with configurable server, list, enable/disable, runs</td>
<td>SEC-AUTH on mobile, TalkBack audit</td>
</tr>
<tr>
<td>Docs</td>
<td>This file, 3 ADRs, OpenAPI</td>
<td>README, HOWTOCONTRIBUTE, post-mortem, audit report</td>
</tr>
</tbody>
</table>
<h3 id="docker-compose-for-the-demo">Docker Compose for the demo</h3>
<p>The requirements no longer impose container names or ports; we keep the classic convention, first implemented in <a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/docker-compose.yml"
><code>explorations/docker-compose.yml</code></a> (where <code>client_web</code> also served the apk on 8081). The real stack is the root <code>docker-compose.yml</code>:</p>
<table>
<thead>
<tr>
<th>Service</th>
<th>Role</th>
<th>Reachable at</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>db</code></td>
<td>PostgreSQL 19, healthcheck <code>pg_isready</code>, named volume</td>
<td>internal only</td>
</tr>
<tr>
<td><code>server</code></td>
<td>Area.Api (API + engine BackgroundServices), waits for <code>db</code> healthy</td>
<td><code>http://localhost:8080</code> (<code>/health</code>, <code>/about.json</code>, <code>/openapi.json</code>)</td>
</tr>
<tr>
<td><code>web</code></td>
<td>Svelte build served by nginx, API URL passed at build time (<code>PUBLIC_API_URL</code>)</td>
<td><code>http://localhost:8081</code></td>
</tr>
<tr>
<td><code>client_mobile</code></td>
<td>Flutter build of the <code>.apk</code>, then served over HTTP (profile <code>mobile</code>, started with <code>docker compose --profile mobile up --build</code>)</td>
<td><code>http://localhost:8082/client.apk</code> (<code>APK_PORT</code>, default 8082)</td>
</tr>
</tbody>
</table>
<p>Changes for the MVP compared to the exploration: <code>.env</code> (never committed) passes <code>TOKEN_ENCRYPTION_KEY</code> (required, generate it with <code>openssl rand -base64 32</code>), <code>CORS_ALLOWED_ORIGINS</code>, <code>NTFY_SERVER</code>, <code>GITHUB_TOKEN</code> and the OAuth2 client ids/secrets to <code>server</code>, <code>PUBLIC_API_URL</code> to <code>web</code> and <code>APK_PORT</code> to <code>client_mobile</code>; <code>EnsureCreated()</code> is replaced by EF Core migrations applied at startup.</p>
<h3 id="what-we-show-live-about-7-minutes">What we show live (about 7 minutes)</h3>
<ol>
<li><code>docker compose up --build</code> from a clean clone (or already running + <code>docker compose ps</code> showing db healthy).</li>
<li><code>curl localhost:8080/health</code> -> <code>database</code>, <code>oidc</code> and <code>scheduler</code> each with a status and a duration (<code>oidc</code> reports <code>not_configured</code> until an OAuth provider is set). <code>localhost:8080/openapi.json</code> -> the API contract. <code>localhost:8080/about.json</code> -> catalogue.</li>
<li>Web client (<code>localhost:8081</code>): register, log in, <strong>Services</strong>: GitHub connected (OAuth2), Discord webhook saved.</li>
<li><strong>Builder</strong>: create “Bug triage” with the wizard (When / Only if / Then / Otherwise). Show a rejected save: reference <code>&#123;&#123;trigger.titel&#125;&#125;</code> -> error under the field.</li>
<li>On GitHub, open an issue <strong>with</strong> label <code>bug</code> -> within ~60 s: Discord alert + ntfy notification on the lead’s phone. Open one <strong>without</strong> the label -> Discord “new issue” only.</li>
<li><strong>Runs</strong> page: two runs, branch <code>then</code> / <code>else</code>, each step with its input and output. Same on the mobile app if available; disable the workflow from the phone, open a new issue, nothing happens.</li>
<li>Dedup: <code>docker compose restart server</code> -> no duplicate message for already-seen issues.</li>
<li>(If time) Show the code of one node and its one-line registration: “this is how a connector is added”.</li>
</ol>
<p>Fallback: a screen recording of steps 3-7 (required when the demo relies on third parties).</p>
<hr>
<h2 id="12-open-questions">12. Open questions</h2>
<ol>
<li><strong>Discord connection:</strong> paste a webhook URL (simple, one channel per connection) or OAuth2 with the <code>webhook.incoming</code> scope (user picks the channel, counts as OAuth2)? And can a user have several Discord channels / GitHub accounts? Today: one connection per service per user (<code>unique(user_id, service_id)</code>).</li>
<li><strong>Missing value policy:</strong> empty string + warning, and permanent failure only if a required param ends up empty. OK for everyone, including the mobile display of warnings?</li>
<li><strong>Translations of the catalogue:</strong> client-side keys from node type ids (proposed) or server-side <code>.resx</code> with <code>Accept-Language</code>?</li>
<li><strong>App sessions:</strong> bearer JWT + refresh token for both clients (proposed), or HttpOnly cookie for the web client (safer against XSS, needs CSRF protection)?</li>
<li><strong>First poll baseline:</strong> when a workflow is enabled, existing items are marked seen without firing. And when it is re-enabled after a week off: fire for what happened meanwhile, or baseline again? (Proposed: baseline again.)</li>
<li><strong>Run history retention:</strong> how long do we keep runs and <code>seen_events</code> (proposed: 30 days for runs, <code>seen_events</code> as long as the area exists)?</li>
<li><strong>Editing an enabled workflow:</strong> keep <code>trigger_state</code> if the trigger params are unchanged, reset (baseline) if the trigger changed. Agreed?</li>
<li><strong>Webhooks:</strong> do we spend time on GitHub webhooks for the final (needs a tunnel for the demo), or stay 100% polling?</li>
<li><strong>Gmail in Google “testing” mode:</strong> test users must be added by hand, and refresh tokens expire after 7 days in testing mode. Who owns the Google Cloud project and the test user list before the demo?</li>
<li><strong>ADR location:</strong> the ADR pages live next to the architecture documentation under <code>/developer/decisions</code>. Confirm before ENG-ADR is evaluated.</li>
</ol>
</article>

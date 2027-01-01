<svelte:head>
  <title>Roadmap - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="roadmap">Roadmap</h1>
<p>3 weeks, from the Plan defense to the <strong>MVP</strong> (end of week 4 of the project). Tasks are tracked in the <strong>GitHub Project</strong>; this file is the reference, and it says what happened, not only what was planned.</p>
<p><strong>MVP workflow:</strong> GitHub new issue → Discord message through a webhook and, only if the title contains <code>urgent</code>, a push notification through ntfy.</p>
<p>The first plan was “GitHub new issue → if label is “bug” → Discord message + Gmail mail (otherwise Discord only)”. It was changed on 08/12 so that the Defense 2 does not depend on OAuth2: the public GitHub repository, the Discord webhook and ntfy need no OAuth2 connection. Gmail (F10) and OAuth2 (F4) moved after the Defense 2 and were finished in sprint 2 and 3 (<a href="/developer/sprint-02">sprint 2</a>, <a href="/developer/sprint-03">sprint 3</a>). The evidence and cost of each change are in <a href="/developer/plan-changes">changes since the plan</a>.</p>
<h2 id="method-and-tools">Method and tools</h2>
<ul>
<li>One-week sprints (Monday to Friday) with a team meeting every Friday: review, retro, planning. One file per sprint in <a
  href="/developer/sprints"
>sprints/</a>.</li>
<li>One branch per task, pull request with one mandatory review, <code>main</code> protected.</li>
<li>CI (GitHub Actions) runs lint, tests and build on every pull request.</li>
</ul>
<h2 id="roles">Roles</h2>
<table>
<thead>
<tr>
<th>Role</th>
<th>Owns</th>
<th>Additional features</th>
<th>Architecture question</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Server</strong></td>
<td>API, database, auth, workflow engine, OpenAPI</td>
<td>ENG-EXT, ENG-RETRY</td>
<td>How does the engine run a workflow, pass data between nodes and handle a failed step?</td>
</tr>
<tr>
<td><strong>Flexible</strong> (mainly server)</td>
<td>Connectors, OAuth2, hooks, CI, Docker</td>
<td>SEC-CRYPTO, SYS-HEALTH</td>
<td>How do hooks detect new events without triggering twice?</td>
</tr>
<tr>
<td><strong>Web</strong></td>
<td>Web client</td>
<td>SEC-DEPS, ENG-ADR</td>
<td>How do we make the workflow builder accessible (wizard vs canvas)?</td>
</tr>
<tr>
<td><strong>Mobile</strong></td>
<td>Flutter app, <code>.apk</code></td>
<td>SEC-AUTH</td>
<td>How does the mobile app log in securely (PKCE, token storage, configurable server)?</td>
</tr>
</tbody>
</table>
<h2 id="services-actions-and-reactions">Services, actions and reactions</h2>
<p>Required: S ≥ 5 (half with OAuth2), A + R ≥ 10.</p>
<table>
<thead>
<tr>
<th>Service</th>
<th>Auth</th>
<th>Actions</th>
<th>Reactions</th>
<th>When</th>
</tr>
</thead>
<tbody>
<tr>
<td>Timer</td>
<td>none</td>
<td>Every X minutes, every day at a time</td>
<td>none</td>
<td>MVP, done</td>
</tr>
<tr>
<td>GitHub</td>
<td>OAuth2 connection declared, a server token for polling</td>
<td>New issue, new pull request</td>
<td>Comment on an issue (create an issue is not built)</td>
<td>MVP, done</td>
</tr>
<tr>
<td>Discord</td>
<td>Webhook</td>
<td>none</td>
<td>Send a message, send an embed</td>
<td>MVP, done</td>
</tr>
<tr>
<td>ntfy</td>
<td>none (a topic)</td>
<td>none</td>
<td>Send a push notification, with or without a priority</td>
<td>Added on 08/12 for the MVP, done</td>
</tr>
<tr>
<td>Gmail</td>
<td>OAuth2</td>
<td>New mail (mail with attachment is not built)</td>
<td>Send a mail</td>
<td>Moved after the MVP on 08/12, done on 12/12</td>
</tr>
<tr>
<td>Notion</td>
<td>OAuth2</td>
<td>New page</td>
<td>Create a page</td>
<td>Not in the first plan, done on 20/12</td>
</tr>
<tr>
<td>Google Drive</td>
<td>OAuth2</td>
<td>New file</td>
<td>Save a file</td>
<td>Final, not started</td>
</tr>
<tr>
<td>Google Calendar</td>
<td>OAuth2</td>
<td>Upcoming event</td>
<td>Create an event</td>
<td>Final, not started</td>
</tr>
</tbody>
</table>
<p>First plan for the final product: <strong>S = 6</strong> (4 OAuth2), <strong>A = 7</strong>, <strong>R = 5</strong>, <strong>A + R = 12</strong>.</p>
<p>Registered in the server on 14/12: <strong>S = 5</strong> (Timer, GitHub, Discord, ntfy, Gmail), <strong>A = 3</strong>, <strong>R = 4</strong>, <strong>A + R = 7</strong>. Drive and Calendar are the missing part to reach S ≥ 5 with half of them on OAuth2 and A + R ≥ 10.</p>
<p>Registered at <code>55614f4</code> (26/12): <strong>S = 6</strong> (3 OAuth2: GitHub, Gmail, Notion), <strong>A = 6</strong>, <strong>R = 7</strong>, <strong>A + R = 13</strong>. Drive and Calendar are not built. Since 16/12 the target is 10 services (<a href="/developer/sprint-03">sprint 3</a>), so 4 are missing.</p>
<h2 id="tasks">Tasks</h2>
<h3 id="server">Server</h3>
<table>
<thead>
<tr>
<th>ID</th>
<th>Task</th>
<th>Week</th>
<th>Depends on</th>
</tr>
</thead>
<tbody>
<tr>
<td>S1</td>
<td>Server skeleton, OpenAPI served</td>
<td>W1</td>
<td>none</td>
</tr>
<tr>
<td>S2</td>
<td>Database schema and migrations</td>
<td>W1</td>
<td>S1</td>
</tr>
<tr>
<td>S3</td>
<td>Register, confirm account, log in</td>
<td>W1–W2</td>
<td>S2</td>
</tr>
<tr>
<td>S4</td>
<td>Node interface and registry (ENG-EXT)</td>
<td>W1–W2</td>
<td>S1</td>
</tr>
<tr>
<td>S5</td>
<td>Save and validate workflows</td>
<td>W2</td>
<td>S2, S4</td>
</tr>
<tr>
<td>S6</td>
<td>OIDC login</td>
<td>W2–W3</td>
<td>S3</td>
</tr>
<tr>
<td>S7</td>
<td>Engine: run nodes, condition, run history</td>
<td>W3</td>
<td>S5, F5</td>
</tr>
<tr>
<td>S8</td>
<td>Retries and duplicate protection (ENG-RETRY, start)</td>
<td>W3</td>
<td>S7</td>
</tr>
<tr>
<td>S9</td>
<td>Docs: workflow model, persistence model</td>
<td>W3</td>
<td>S7</td>
</tr>
</tbody>
</table>
<h3 id="flexible">Flexible</h3>
<table>
<thead>
<tr>
<th>ID</th>
<th>Task</th>
<th>Week</th>
<th>Depends on</th>
</tr>
</thead>
<tbody>
<tr>
<td>F1</td>
<td>CI: lint, tests, build on every PR</td>
<td>W1</td>
<td>none</td>
</tr>
<tr>
<td>F2</td>
<td>Docker Compose: database, server, web</td>
<td>W1–W2</td>
<td>S1</td>
</tr>
<tr>
<td>F3</td>
<td>Timer service and scheduler</td>
<td>W1</td>
<td>S1</td>
</tr>
<tr>
<td>F4</td>
<td>OAuth2 connection and token storage</td>
<td>W1–W2</td>
<td>S3</td>
</tr>
<tr>
<td>F5</td>
<td>Hook runner without duplicate triggers</td>
<td>W2</td>
<td>S2, F3</td>
</tr>
<tr>
<td>F6</td>
<td><code>about.json</code> from the node registry</td>
<td>W2</td>
<td>S4</td>
</tr>
<tr>
<td>F7</td>
<td>GitHub and Discord connectors</td>
<td>W2</td>
<td>S4, F4</td>
</tr>
<tr>
<td>F8</td>
<td>OpenAPI contract test in CI</td>
<td>W2</td>
<td>S1, F1</td>
</tr>
<tr>
<td>F9</td>
<td><code>/health</code> endpoint (SYS-HEALTH)</td>
<td>W2</td>
<td>S1</td>
</tr>
<tr>
<td>F10</td>
<td>Gmail connector</td>
<td>W3</td>
<td>F4</td>
</tr>
<tr>
<td>F11</td>
<td>Tokens encrypted at rest (SEC-CRYPTO)</td>
<td>W3</td>
<td>F4</td>
</tr>
</tbody>
</table>
<h3 id="web">Web</h3>
<table>
<thead>
<tr>
<th>ID</th>
<th>Task</th>
<th>Week</th>
<th>Depends on</th>
</tr>
</thead>
<tbody>
<tr>
<td>W1</td>
<td>Skeleton, shared components, FR/EN</td>
<td>W1</td>
<td>none</td>
</tr>
<tr>
<td>W2</td>
<td>Register and login screens, API client from OpenAPI</td>
<td>W1–W2</td>
<td>S1, S3</td>
</tr>
<tr>
<td>W3</td>
<td>ADRs: first 3 decision records (ENG-ADR)</td>
<td>W1–W3</td>
<td>none</td>
</tr>
<tr>
<td>W4</td>
<td>Dependency scan in CI (SEC-DEPS)</td>
<td>W2</td>
<td>F1</td>
</tr>
<tr>
<td>W5</td>
<td>Services screen, connect with OAuth2</td>
<td>W2</td>
<td>F4, F6</td>
</tr>
<tr>
<td>W6</td>
<td>Builder wizard: When / Only if / Then</td>
<td>W2–W3</td>
<td>S5, F6</td>
</tr>
<tr>
<td>W7</td>
<td>Automations list and executions</td>
<td>W3</td>
<td>S7</td>
</tr>
<tr>
<td>W8</td>
<td>Accessibility pass (axe, keyboard, contrast)</td>
<td>W3</td>
<td>W5–W7</td>
</tr>
</tbody>
</table>
<h3 id="mobile">Mobile</h3>
<table>
<thead>
<tr>
<th>ID</th>
<th>Task</th>
<th>Week</th>
<th>Depends on</th>
</tr>
</thead>
<tbody>
<tr>
<td>M1</td>
<td>Flutter spike tested with TalkBack</td>
<td>W1</td>
<td>none</td>
</tr>
<tr>
<td>M2</td>
<td>Configurable server address and login</td>
<td>W2</td>
<td>S3</td>
</tr>
<tr>
<td>M3</td>
<td>Secure login: PKCE, secure token storage (SEC-AUTH, start)</td>
<td>W2–W3</td>
<td>M2, S6</td>
</tr>
<tr>
<td>M4</td>
<td>Automations list (on/off), executions, FR/EN</td>
<td>W3</td>
<td>S7, M2</td>
</tr>
<tr>
<td>M5</td>
<td><code>.apk</code> built by Docker Compose</td>
<td>W3</td>
<td>M4, F2</td>
</tr>
<tr>
<td>M6</td>
<td>MVP demo script</td>
<td>W3</td>
<td>S7, W6, M4</td>
</tr>
</tbody>
</table>
<h2 id="what-changed-since-the-plan">What changed since the plan</h2>
<ul>
<li><strong>08/12:</strong> the MVP workflow no longer needs OAuth2 (see above). F4 (OAuth2 connection and token storage) and F10 (Gmail connector) moved after the Defense 2; S3 lost the account confirmation, which also moved after it.</li>
<li><strong>08/12:</strong> four tasks were added to sprint 2: S12 (CORS policy), W11 (serve the real web client in Docker Compose), W12 (ADRs moved to Accepted) and F16 (ntfy connector, which takes the place of Gmail in the MVP).</li>
<li><strong>Ahead of plan:</strong> F4, F10 and F11 (tokens encrypted at rest) were merged on 12/12, before the Defense 2.</li>
<li><strong>Taken over:</strong> F6 (<code>about.json</code>) by Arthur P, F1 (CI) by Eliott.</li>
<li><strong>Sprint 3:</strong> OIDC login (S6) with Google, the OAuth2 screens of the web client (W5) and nodes that receive the user's stored connection. The mobile OAuth2 screen (M7) is still not built. Details in <a href="/developer/sprint-03">sprint 3</a>.</li>
<li><strong>15/12:</strong> Timer, GitHub, Discord and ntfy each gained a second node.</li>
<li><strong>16/12:</strong> decided: 10 services for the final product, without the Code step and the utility nodes.</li>
<li><strong>20/12:</strong> Notion connector; rate limits and return page allow list on sign-in.</li>
<li><strong>21/12:</strong> account confirmation by mail, retries and replay of failed runs on the server; a four-reaction demo example that uses Gmail.</li>
</ul>
<h2 id="checkpoints">Checkpoints</h2>
<table>
<thead>
<tr>
<th>When</th>
<th>We can show</th>
</tr>
</thead>
<tbody>
<tr>
<td>End of W1</td>
<td>Compose starts, CI runs, clients show a skeleton</td>
</tr>
<tr>
<td>Middle of W2</td>
<td>OpenAPI stable, clients build against it</td>
</tr>
<tr>
<td>End of W2</td>
<td>GitHub issue → Discord message (without the engine)</td>
</tr>
<tr>
<td>Middle of W3</td>
<td>MVP workflow runs, both clients display it</td>
</tr>
<tr>
<td>Last 2 days</td>
<td>Feature freeze, fixes, demo rehearsal</td>
</tr>
</tbody>
</table>
<h2 id="risks">Risks</h2>
<table>
<thead>
<tr>
<th>Risk</th>
<th>Mitigation</th>
</tr>
</thead>
<tbody>
<tr>
<td>Server is a bottleneck</td>
<td>Schema and OpenAPI agreed by end of W1; Flexible takes server tasks</td>
</tr>
<tr>
<td>Google OAuth2 needs test users</td>
<td>Create them in W1, start with GitHub</td>
</tr>
<tr>
<td>Flutter build in Docker fails</td>
<td>Build the <code>.apk</code> outside Docker for the MVP and document it</td>
</tr>
</tbody>
</table>
<h2 id="after-the-mvp">After the MVP</h2>
<p>Drive and Calendar connectors, the other services up to 10, the mobile OAuth2 screen (M7), remaining additional features, accessibility audit report, post-mortem, final defense. <code>README.md</code> and <code>HOWTOCONTRIBUTE.md</code> exist already and are kept up to date with each change.</p>
</article>

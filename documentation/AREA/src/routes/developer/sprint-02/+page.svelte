<svelte:head>
  <title>Sprint 2 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-2-0712-1112">Sprint 2: 07/12 → 11/12</h1>
<p><strong>Goal:</strong> everything the <strong>Defense 2 (MVP)</strong> asks for. Every part starts with <code>docker compose up --build</code>, and the MVP workflow runs end to end and can be tested on the web <strong>and</strong> on mobile: a new GitHub issue posts a Discord message through a webhook and, only if its title contains <code>urgent</code>, also sends a push notification through ntfy (1 trigger, 2 reactions, 1 condition).
<strong>Meeting:</strong> Friday 11/12 (defense rehearsal)</p>
<blockquote>
<p>Codes: <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#task-codes">explanation</a>).<br>
🔴 = <strong>mandatory</strong> for the Defense 2. Without these tasks the MVP is not validated. <em>Bonus</em> tasks are done only once everything else is finished.</p>
</blockquote>
<blockquote>
<p><strong>Changed on 08/12:</strong> the MVP workflow was "new GitHub issue → if label <code>bug</code>: Discord + Gmail, otherwise Discord only". It now uses only services that need no OAuth2 (public GitHub repository, Discord webhook, ntfy), so the Defense 2 no longer depends on OAuth2. Gmail (F10) and OAuth2 (F4) move after the Defense 2. The reasons are part of the plan analysis (<a href="https://github.com/Yoyott29/Area/issues/47" rel="nofollow">#47</a>) and written in <a href="/developer/plan-changes">changes since the plan</a>.</p>
</blockquote>

<h2 id="what-the-defense-2-asks-for">What the Defense 2 asks for</h2>
<table>
<thead><tr><th>Requirement</th><th>Type</th><th>Tasks</th></tr></thead>
<tbody>
<tr><td>Every part works and starts</td><td>🔴 mandatory</td><td>S2, F2, W1, W11, M2, M5</td></tr>
<tr><td>One complete workflow, testable on web and mobile</td><td>🔴 mandatory</td><td>S3, S5, S7, S12, F5, F6, F7, F16, W2, W6, W7, M4, M8, M10</td></tr>
<tr><td>Reproducible deployment: anyone starts it with the same commands</td><td>expected</td><td>F2, M5, test on a clean clone</td></tr>
<tr><td>Workflow with 1 trigger, at least 2 reactions and 1 condition</td><td>expected</td><td>MVP workflow (S7, F7, F16)</td></tr>
<tr><td>First technical documentation of the core architecture</td><td>expected</td><td>Archi</td></tr>
<tr><td>Updated plan + analysis of the changes since the Defense Plan</td><td>expected</td><td>Plan</td></tr>
<tr><td>Demonstrable progress on at least 1/3 of the catalogue points</td><td>expected</td><td>ENG-EXT, SYS-HEALTH, SEC-DEPS, ENG-ADR</td></tr>
<tr><td>Revised selection of the additional features</td><td>optional</td><td>decision at the 11/12 meeting</td></tr>
</tbody>
</table>

<h2 id="milestones-of-the-week">Milestones of the week</h2>
<ul>
<li><strong>Monday 07/12:</strong> database migrated, and <code>docker compose up --build</code> starts the database, the server and the web client from the repository root.</li>
<li><strong>Tuesday 08/12:</strong> stable OpenAPI (auth, workflows). The clients code against it.</li>
<li><strong>Wednesday 09/12:</strong> a GitHub issue sends a Discord message (without the engine). The APK comes out of Docker Compose.</li>
<li><strong>Thursday 10/12:</strong> complete MVP workflow (condition + ntfy), created from the web, visible and testable on mobile.</li>
<li><strong>Friday 11/12:</strong> docs delivered, defense rehearsal.</li>
<li><strong>Saturday 13/12:</strong> test on a clean clone, last fixes before the Defense 2.</li>
</ul>

<h2 id="arthur-p-back-s">Arthur P (back end, S)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>S3</strong>: register and log in; account confirmation moves after the Defense 2 (<a href="https://github.com/Yoyott29/Area/issues/4" rel="nofollow">#4</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>S5</strong>: save and validate workflows (<a href="https://github.com/Yoyott29/Area/issues/6" rel="nofollow">#6</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>S7</strong>: engine: run the nodes, the condition, run history (<a href="https://github.com/Yoyott29/Area/issues/8" rel="nofollow">#8</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>S12</strong>: CORS policy on the server, otherwise the browser blocks the web client's calls (<code>:8081</code>) to the API (<code>:8080</code>) (<a href="https://github.com/Yoyott29/Area/issues/81" rel="nofollow">#81</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>F6</strong>: <code>about.json</code> from the registry (<a href="https://github.com/Yoyott29/Area/issues/31" rel="nofollow">#31</a>): taken over from JB, direct follow-up of S4</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>Archi</strong>: validate <a href="/developer/architecture">the architecture</a> and the <a href="/developer/decisions">ADRs</a> as a team, then update the architecture with what is actually coded (<a href="https://github.com/Yoyott29/Area/issues/13" rel="nofollow">#13</a>) <em>(ADRs accepted on 10/12, architecture page aligned with the code)</em></li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Plan</strong>: updated roadmap + analysis of the changes since the Defense Plan (<a href="https://github.com/Yoyott29/Area/issues/47" rel="nofollow">#47</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>ENG-EXT</strong>: demonstrable proof: GitHub, Discord and ntfy added without touching the engine <em>(Gmail was added the same way)</em></li>
</ul>

<h2 id="jb-flexible-f">JB (flexible, F)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>S2</strong>: validate <a href="/developer/database">the database schema</a> and write the EF Core migrations (<a href="https://github.com/Yoyott29/Area/issues/3" rel="nofollow">#3</a>): Monday, the whole back end depends on it</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>F2</strong>: Docker Compose at the repository root (database, server, web, APK build) + <code>.env.example</code> (<a href="https://github.com/Yoyott29/Area/issues/17" rel="nofollow">#17</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>F5</strong>: hook runner without duplicate triggers (<a href="https://github.com/Yoyott29/Area/issues/30" rel="nofollow">#30</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>F7</strong>: GitHub new-issue trigger and Discord webhook reaction (<a href="https://github.com/Yoyott29/Area/issues/32" rel="nofollow">#32</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>F16</strong>: ntfy connector, push notification reaction (<a href="https://github.com/Yoyott29/Area/issues/84" rel="nofollow">#84</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled checked> <strong>F9</strong>: <code>/health</code> endpoint that says which dependency is down, SYS-HEALTH (<a href="https://github.com/Yoyott29/Area/issues/18" rel="nofollow">#18</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <em>After the Defense 2</em> <strong>F4</strong>: OAuth2 connection + token storage (<a href="https://github.com/Yoyott29/Area/issues/29" rel="nofollow">#29</a>), with the Google OAuth2 test users <em>(server side done; the web and mobile screens are still in progress)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <em>After the Defense 2</em> <strong>F10</strong>: Gmail connector (<a href="https://github.com/Yoyott29/Area/issues/34" rel="nofollow">#34</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <em>Bonus</em> <strong>F11</strong>: start SEC-CRYPTO, tokens encrypted in the database (<a href="https://github.com/Yoyott29/Area/issues/35" rel="nofollow">#35</a>) <em>(encrypted with AES-256-GCM, evidence note in documentation/security/token-encryption.md)</em></li>
</ul>

<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>W1</strong>: Svelte web client skeleton (shared components, FR/EN) (<a href="https://github.com/Yoyott29/Area/issues/19" rel="nofollow">#19</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>W2</strong>: register / login screens + API client generated from the OpenAPI document (<a href="https://github.com/Yoyott29/Area/issues/36" rel="nofollow">#36</a>) <em>(the API client is a set of small fetch modules, not generated)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>W6</strong>: When / Only if / Then builder, at least enough to create the MVP workflow (<a href="https://github.com/Yoyott29/Area/issues/40" rel="nofollow">#40</a>) <em>(every reaction goes under the condition for now)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>W7</strong>: automations list + runs (<a href="https://github.com/Yoyott29/Area/issues/41" rel="nofollow">#41</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>W11</strong>: serve the real client (<code>src/web-client</code>) in Docker Compose instead of the exploration client (<a href="https://github.com/Yoyott29/Area/issues/80" rel="nofollow">#80</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W5</strong>: services screen (<a href="https://github.com/Yoyott29/Area/issues/39" rel="nofollow">#39</a>): without OAuth2 for the Defense 2, the webhook URL and the ntfy topic can be entered in the builder <em>(in review: PR #121)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>F1</strong>: CI (build + tests on every PR) (<a href="https://github.com/Yoyott29/Area/issues/16" rel="nofollow">#16</a>): taken over from JB, W4 depends on it</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>W4</strong>: dependency scan that blocks the PR in CI, SEC-DEPS (<a href="https://github.com/Yoyott29/Area/issues/38" rel="nofollow">#38</a>) <em>(npm audit on the web client)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>W3</strong>: ADRs, ENG-ADR: the 3 move to Accepted once the architecture is validated (<a href="https://github.com/Yoyott29/Area/issues/37" rel="nofollow">#37</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>W12</strong>: move the 3 ADRs from Proposed to Accepted, to show ENG-ADR (<a href="https://github.com/Yoyott29/Area/issues/82" rel="nofollow">#82</a>)</li>
</ul>

<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>M2</strong>: Flutter app skeleton, "server address" screen (<a href="https://github.com/Yoyott29/Area/issues/25" rel="nofollow">#25</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>M10</strong>: register and log in with email and password (<a href="https://github.com/Yoyott29/Area/issues/85" rel="nofollow">#85</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>M5</strong>: APK built by Docker Compose, to be proven on Wednesday (<a href="https://github.com/Yoyott29/Area/issues/45" rel="nofollow">#45</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>M4</strong>: automations list (on/off) + runs (<a href="https://github.com/Yoyott29/Area/issues/44" rel="nofollow">#44</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>M8</strong>: run the MVP workflow from mobile and show its run (<a href="https://github.com/Yoyott29/Area/issues/59" rel="nofollow">#59</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>M6</strong>: MVP demo script (<a href="https://github.com/Yoyott29/Area/issues/46" rel="nofollow">#46</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <em>Bonus</em> <strong>M7</strong>: services screen, OAuth2 connection (<a href="https://github.com/Yoyott29/Area/issues/58" rel="nofollow">#58</a>)</li>
</ul>

<h2 id="everyone">Everyone</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>Clean clone:</strong> by Saturday 13/12, one member clones the repository, follows the README only and runs <code>docker compose up --build</code> <em>(done on 12/12 and 13/12)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> 🔴 <strong>Demo:</strong> MVP workflow tested end to end from the web and from mobile</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Defense:</strong> prepare the Defense 2, everyone explains their own contribution (<a href="https://github.com/Yoyott29/Area/issues/49" rel="nofollow">#49</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Additional features:</strong> decide the final selection at the 11/12 meeting and update <a href="/developer/additional-features">the features page</a></li>
<li class="task-list-item"><input type="checkbox" disabled> Every PR adds its tests</li>
</ul>

<h2 id="catalogue-progress-to-show">Catalogue: progress to show</h2>
<p>We need <strong>demonstrable</strong> progress on at least 4 of the 11 selected points.</p>
<table>
<thead><tr><th>Feature</th><th>Pts</th><th>What we show at the Defense 2</th><th>Task</th></tr></thead>
<tbody>
<tr><td>ENG-EXT</td><td>2</td><td>GitHub, Discord and ntfy added without changing the engine, <code>about.json</code> generated</td><td>S4, F6, F7, F16</td></tr>
<tr><td>SYS-HEALTH</td><td>1</td><td><code>/health</code> reports an error when the database is stopped</td><td>F9</td></tr>
<tr><td>SEC-DEPS</td><td>1</td><td>a PR with a vulnerable dependency is blocked by the CI</td><td>F1, W4</td></tr>
<tr><td>ENG-ADR</td><td>1</td><td>the 3 ADRs Accepted, including the one on the engine</td><td>W3, W12</td></tr>
</tbody>
</table>
<p><strong>Total: 5 points</strong> (1 point of margin). SEC-CRYPTO (F11) is a bonus.</p>

<h2 id="watch-out">Watch out</h2>
<ul>
<li>The back end is the bottleneck: S2 blocks S3, S5 and S7, and the web and mobile screens wait for the S3 and S5 routes, so those routes come first in the OpenAPI document.</li>
<li>If the back end is late on Wednesday, one of the clients takes the Discord connector.</li>
<li>Mobile must test the workflow, not only display it: M8 is mandatory.</li>
<li>If the APK does not come out of Docker Compose on Wednesday, build it outside Docker and document the workaround.</li>
</ul>

<h2 id="review-filled-in-at-the-1112-meeting">Review (filled in at the 11/12 meeting)</h2>
<ul>
<li>Done: every 🔴 task of the server, flexible, web and mobile lists. The MVP workflow runs end to end from a clean clone (database, server, web client and <code>.apk</code> from Docker Compose), and is tested from the web and from mobile. Ahead of plan: OAuth2 connections and token encryption on the server (F4, F11) and the Gmail connector (F10).</li>
<li>Carried over to sprint 3: the plan analysis (#47), the web and mobile OAuth2 screens (W5, M7), the Defense 2 preparation (#49), and merging <code>dev</code> into <code>main</code> so that a default clone gets the stack.</li>
<li>Retro, what went well: every 🔴 task was merged and the clean-clone test was done on 12/12 and 13/12, before the Defense 2. The API now has a contract test in CI (<code>3007645</code>) and the automation routes are tested against a real database (<code>6a3f1c6</code>). Changing the MVP workflow on 08/12 removed the OAuth2 dependency, and F4, F10 and F11 were still merged on 12/12.</li>
<li>Retro, what did not: bugs found after the tasks were ticked and fixed on 12–13/12: <code>/health</code> did not query the database (<code>bc2d11c</code>), a trigger fired on issues that existed before the workflow (<code>b68745e</code>), the run history did not say what the engine did (<code>f488b61</code>), PATCH reset <code>enabled</code> (<code>e6ad259</code>), CORS refused <code>127.0.0.1</code> (<code>821dae8</code>), a fresh clone did not start from a single copy of <code>.env</code> (<code>b82fb13</code>) and validation answers were not in French (<code>25441c0</code>). Two features (OpenAPI examples, French catalogue) were committed twice on 13/12, under two authors, with the same titles (<code>36b9786</code> and <code>ff60327</code>, then <code>4b5f599</code> and <code>722bd6a</code>). The ticks on this page were updated on 14/12 (<code>69a0cc7</code>), after the work.</li>
<li>Retro, what we would change: a task is ticked after the demo script of the week has run on a clean clone, not after the code is merged; one person per task, announced on the issue, to avoid committing the same feature twice; tick the page in the PR that finishes the task.</li>
</ul>
</article>

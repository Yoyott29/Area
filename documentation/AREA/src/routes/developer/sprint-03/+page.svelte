<svelte:head>
  <title>Sprint 3 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-3-1712-0301">Sprint 3: 17/12 → 03/01</h1>
<p><strong>Goal:</strong> the <strong>final product</strong>, finished on Sunday 03/01, the last day of the winter break. Fewer features than planned, but every one of them finished and observable live: <strong>10 services</strong>, a web client that builds and monitors workflows, a mobile client that monitors them, and every requirement of the subject and of the 7 selected additional features delivered.
<strong>Meetings:</strong> Friday 18/12 (kick-off, services choice), Wednesday 23/12, Wednesday 30/12 (feature freeze), Sunday 03/01 (review). All online.</p>
<blockquote>
<p>Codes: <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#task-codes">explanation</a>).<br>
Every task is an issue in the <strong>Sprint 3</strong> milestone of the GitHub Project, with its owner, priority, size and dates.</p>
</blockquote>
<blockquote>
<p><strong>Changed on 16/12:</strong> the scope is reduced. The catalogue stops at 10 services, chosen by the team at the 18/12 meeting (5 are on <code>dev</code> today). The work done outside the product on a much larger catalogue stays out of it; only the parts below are brought in, in small pull requests: the web pages, the run history and stats routes, the connections routes and the engine with Then / Else branches. The Code step and the data / logic utility nodes are dropped.</p>
</blockquote>

<h2 id="what-each-client-does">What each client does</h2>
<table>
<thead><tr><th>Feature</th><th>Web</th><th>Mobile</th></tr></thead>
<tbody>
<tr><td>Navigation to every page</td><td>menu on the left, folds into a drawer on a small screen</td><td>menu at the top, drop-down list</td></tr>
<tr><td>Register, confirm the account, sign in (password or Google)</td><td>yes</td><td>yes</td></tr>
<tr><td>Dashboard (workflows, runs today, success rate, failures)</td><td>yes</td><td>yes</td></tr>
<tr><td>Workflows list, <strong>run now</strong>, <strong>turn on / off</strong></td><td>yes</td><td>yes</td></tr>
<tr><td>See a workflow (trigger, condition, Then <strong>and Else</strong>, data mapping)</td><td>yes</td><td>yes, read only</td></tr>
<tr><td><strong>Create and edit</strong> a workflow (simple builder + canvas), delete, duplicate</td><td>yes</td><td><strong>no</strong>: the builder is web only</td></tr>
<tr><td>Logs: every run, each step, errors, <strong>replay</strong> a failed run</td><td>yes</td><td>yes</td></tr>
<tr><td>Services: connect (OAuth2 or API key), disconnect, see actions / reactions</td><td>yes</td><td>yes</td></tr>
<tr><td>Settings (language, theme / server address, sign out)</td><td>yes</td><td>yes</td></tr>
</tbody>
</table>

<h2 id="milestones">Milestones</h2>
<ul>
<li><strong>Friday 18/12:</strong> backlog stack (PR #175) merged into <code>dev</code>; the 5 missing services chosen and assigned.</li>
<li><strong>Monday 21/12:</strong> server routes on <code>dev</code>: connections, run history, stats, engine with Then / Else. The clients code against them.</li>
<li><strong>Wednesday 23/12:</strong> the 5 new services merged; account confirmation done; web shell and mobile menu merged.</li>
<li><strong>24/12 → 26/12:</strong> break.</li>
<li><strong>Wednesday 30/12: feature freeze.</strong> Every page on both clients, every additional feature complete. After this, only fixes, tests and docs.</li>
<li><strong>31/12 → 01/01:</strong> break.</li>
<li><strong>Saturday 02/01:</strong> clean clone, accessibility audit, every acceptance criterion rehearsed live.</li>
<li><strong>Sunday 03/01:</strong> post-mortem, presentation, fallback recording, sprint review.</li>
</ul>

<h2 id="services">Services: 10 by the end of the sprint</h2>
<p>The team chooses the 5 missing services together (<a href="https://github.com/Yoyott29/Area/issues/177" rel="nofollow">#177</a>). No service is decided in advance. Each one must:</p>
<ul>
<li>offer <strong>at least 2 components</strong> (ideally 1 action and 1 reaction), each with a real use case;</li>
<li>keep at least <strong>half of the 10 services on OAuth2</strong>: GitHub and Gmail already are, so at least 3 of the 5 new ones;</li>
<li>be connectable from <strong>both</strong> clients, because the count is made on the less complete client;</li>
<li>work with a free account, so it can be demonstrated live.</li>
</ul>

<h2 id="arthur-p-back-s">Arthur P (back end, S, then web)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>S18</strong>: list, save (API key) and remove a user's connections (<a href="https://github.com/Yoyott29/Area/issues/178" rel="nofollow">#178</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S19</strong>: run history across workflows and dashboard stats (<a href="https://github.com/Yoyott29/Area/issues/179" rel="nofollow">#179</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S21</strong>: engine runs a graph with Then / Else, structure checked on save, full save of a workflow (<a href="https://github.com/Yoyott29/Area/issues/183" rel="nofollow">#183</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S22</strong>: workflow settings: retry, failure email (Gmail), incoming webhook (<a href="https://github.com/Yoyott29/Area/issues/184" rel="nofollow">#184</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S20</strong>: 2 of the chosen services (<a href="https://github.com/Yoyott29/Area/issues/180" rel="nofollow">#180</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S3</strong>: account confirmation, server side (<a href="https://github.com/Yoyott29/Area/issues/4" rel="nofollow">#4</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S8</strong>: finish ENG-RETRY: policy in configuration, reactions retried without duplicate effect (<a href="https://github.com/Yoyott29/Area/issues/9" rel="nofollow">#9</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Hooks never lose nor repeat an event when one poll returns several (<a href="https://github.com/Yoyott29/Area/issues/110" rel="nofollow">#110</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S11</strong>: meaningful workflow with at least 4 reactions for the final demo (<a href="https://github.com/Yoyott29/Area/issues/51" rel="nofollow">#51</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S9</strong>: docs: workflow model, failure semantics, persistence, empty-branch and missing-value rules, <code>about.json</code> schema (<a href="https://github.com/Yoyott29/Area/issues/27" rel="nofollow">#27</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Web pages with Eliott: W13, W14, W16, W17 (below)</li>
<li class="task-list-item"><input type="checkbox" disabled> Board cleaned so Sprint 1 and 2 show what happened (<a href="https://github.com/Yoyott29/Area/issues/201" rel="nofollow">#201</a>)</li>
</ul>

<h2 id="jb-flexible-f">JB (flexible, F, then mobile)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> Backlog stack (PR #175) reviewed and merged (<a href="https://github.com/Yoyott29/Area/issues/195" rel="nofollow">#195</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F17</strong>: 3 of the chosen services (<a href="https://github.com/Yoyott29/Area/issues/181" rel="nofollow">#181</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M9</strong>: SEC-AUTH server side: rate limits, redirect allow list, replayed callback, evidence note (<a href="https://github.com/Yoyott29/Area/issues/60" rel="nofollow">#60</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F18</strong>: SEC-CRYPTO, every criterion checked live (<a href="https://github.com/Yoyott29/Area/issues/199" rel="nofollow">#199</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F14</strong>: deploy the product without manual steps (<a href="https://github.com/Yoyott29/Area/issues/54" rel="nofollow">#54</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M13</strong>: mobile logs screen, with Arthur V (<a href="https://github.com/Yoyott29/Area/issues/192" rel="nofollow">#192</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S10</strong>: docs: identity linking and delegated credentials lifecycle (<a href="https://github.com/Yoyott29/Area/issues/50" rel="nofollow">#50</a>)</li>
</ul>

<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>W13</strong>: app shell, left menu, UI kit, landing and sign-in pages, with Arthur P (<a href="https://github.com/Yoyott29/Area/issues/182" rel="nofollow">#182</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W14</strong>: dashboard and workflows pages: run now, on / off, edit, duplicate, delete (<a href="https://github.com/Yoyott29/Area/issues/185" rel="nofollow">#185</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W16</strong>: editor, simple builder and canvas, <strong>Else and data mapping in both modes</strong> (<a href="https://github.com/Yoyott29/Area/issues/187" rel="nofollow">#187</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W17</strong>: services and settings pages (<a href="https://github.com/Yoyott29/Area/issues/188" rel="nofollow">#188</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W18</strong>: logs page with each run's details (<a href="https://github.com/Yoyott29/Area/issues/189" rel="nofollow">#189</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W15</strong>: workflow settings tab (<a href="https://github.com/Yoyott29/Area/issues/186" rel="nofollow">#186</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W19</strong>: inspect and replay a failed run, web part (<a href="https://github.com/Yoyott29/Area/issues/196" rel="nofollow">#196</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S3</strong>: account confirmation pages (<a href="https://github.com/Yoyott29/Area/issues/4" rel="nofollow">#4</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W20</strong>: SEC-DEPS on the server and the mobile app too, with a report (<a href="https://github.com/Yoyott29/Area/issues/197" rel="nofollow">#197</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W21</strong>: ADRs for the builder form and the graph engine (<a href="https://github.com/Yoyott29/Area/issues/198" rel="nofollow">#198</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W8</strong>: accessibility pass (<a href="https://github.com/Yoyott29/Area/issues/42" rel="nofollow">#42</a>), <strong>W9</strong>: responsive and visual consistency, with Arthur V (<a href="https://github.com/Yoyott29/Area/issues/56" rel="nofollow">#56</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W10</strong>: accessibility audit report for both clients, with Arthur V (<a href="https://github.com/Yoyott29/Area/issues/57" rel="nofollow">#57</a>)</li>
</ul>

<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>M11</strong>: top menu and settings screen (<a href="https://github.com/Yoyott29/Area/issues/190" rel="nofollow">#190</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M12</strong>: workflows: run now, on / off, read-only view <strong>with the Else branch</strong>; no create, edit or delete (<a href="https://github.com/Yoyott29/Area/issues/191" rel="nofollow">#191</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M7</strong>: services screen for the 10 services, OAuth2 and API key (<a href="https://github.com/Yoyott29/Area/issues/58" rel="nofollow">#58</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M14</strong>: dashboard screen, with JB (<a href="https://github.com/Yoyott29/Area/issues/193" rel="nofollow">#193</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M13</strong>: logs screen, with JB (<a href="https://github.com/Yoyott29/Area/issues/192" rel="nofollow">#192</a>), and <strong>W19</strong> replay on mobile (<a href="https://github.com/Yoyott29/Area/issues/196" rel="nofollow">#196</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M3</strong>: SEC-AUTH on the mobile login: Google sign-in with PKCE, allow list, secure storage (<a href="https://github.com/Yoyott29/Area/issues/43" rel="nofollow">#43</a>, <a href="https://github.com/Yoyott29/Area/issues/7" rel="nofollow">#7</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>S3</strong>: account confirmation screens (<a href="https://github.com/Yoyott29/Area/issues/4" rel="nofollow">#4</a>)</li>
</ul>

<h2 id="everyone">Everyone</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> Choose the 5 missing services on 18/12 (<a href="https://github.com/Yoyott29/Area/issues/177" rel="nofollow">#177</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F15</strong>: tests on success and failure paths, each on their part (<a href="https://github.com/Yoyott29/Area/issues/55" rel="nofollow">#55</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Every acceptance criterion of the 7 additional features rehearsed live (<a href="https://github.com/Yoyott29/Area/issues/200" rel="nofollow">#200</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <code>README.md</code> (setup, operation, public API) and <code>HOWTOCONTRIBUTE.md</code> (add a service, an action, a reaction, a node) (<a href="https://github.com/Yoyott29/Area/issues/61" rel="nofollow">#61</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Post-mortem (<a href="https://github.com/Yoyott29/Area/issues/62" rel="nofollow">#62</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Presentation, live demo and fallback recording (<a href="https://github.com/Yoyott29/Area/issues/63" rel="nofollow">#63</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Individual architecture defense notes, one per member (<a href="https://github.com/Yoyott29/Area/issues/64" rel="nofollow">#64</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Final check on a clean clone (<a href="https://github.com/Yoyott29/Area/issues/194" rel="nofollow">#194</a>)</li>
</ul>

<h2 id="subject-checklist">Subject checklist</h2>
<p>Every line is checked on a clean clone on Saturday 02/01. A box is ticked only when it can be shown live.</p>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> Create <strong>and confirm</strong> an account; sign in with a password and with OIDC (Google), on both clients</li>
<li class="task-list-item"><input type="checkbox" disabled> S = 10 services, at least 5 on OAuth2, each with at least 2 components; A + R ≥ 10, counted on the mobile client</li>
<li class="task-list-item"><input type="checkbox" disabled> Workflows: linear chain, at most one condition with Then and Else, branches end the workflow, checked on save; no condition and single reaction stay valid</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Else</strong> built from the web (both modes), saved, run, and shown on mobile</li>
<li class="task-list-item"><input type="checkbox" disabled> Data between nodes: declared keys, unknown references refused on save, missing values handled as documented, no code evaluated</li>
<li class="task-list-item"><input type="checkbox" disabled> A meaningful workflow with at least 4 reactions, run live</li>
<li class="task-list-item"><input type="checkbox" disabled> Hooks run with no client open and never trigger twice on the same event</li>
<li class="task-list-item"><input type="checkbox" disabled> Mobile: lists workflows, turns them on / off, shows what they did; no builder; server address configurable</li>
<li class="task-list-item"><input type="checkbox" disabled> OpenAPI served with a browsable interface, covers every route the clients call and their errors, a test fails when it disagrees with the code</li>
<li class="task-list-item"><input type="checkbox" disabled> <code>about.json</code> lists every service, action and reaction with ids, descriptions and parameters; clients hard-code no catalogue; schema documented and versioned</li>
<li class="task-list-item"><input type="checkbox" disabled> Both clients: WCAG AA, French and English on the whole main flow, responsive, visually consistent</li>
<li class="task-list-item"><input type="checkbox" disabled> <code>docker compose up --build</code> serves the server and the web client and produces the APK; the README states the commands and addresses</li>
<li class="task-list-item"><input type="checkbox" disabled> CI runs lint, tests and build on every contribution, and deploys the product without manual steps</li>
<li class="task-list-item"><input type="checkbox" disabled> Additional features: ENG-EXT, ENG-RETRY, SEC-CRYPTO, SYS-HEALTH, SEC-AUTH, SEC-DEPS, ENG-ADR (11 points, 8 required), every criterion observable; security evidence in the template</li>
<li class="task-list-item"><input type="checkbox" disabled> Docs: README, HOWTOCONTRIBUTE, workflow model and failure semantics, persistence, identity linking and credentials lifecycle, where each criterion is observed, ADRs with revisions</li>
<li class="task-list-item"><input type="checkbox" disabled> Accessibility audit report, final planning pages, post-mortem, individual notes, presentation and fallback recording</li>
</ul>

<h2 id="watch-out">Watch out</h2>
<ul>
<li>A feature shown on one client only counts for nothing: check web <strong>and</strong> mobile for every item, down to the Else branch and the replay button.</li>
<li>The web pages come from existing code: port them in small pull requests so each one can be reviewed, and drop what is out of scope instead of hiding it.</li>
<li>Nobody works on 24–26/12 and 31/12–01/01: the freeze on 30/12 does not move.</li>
<li>Services that rely on third parties need a fallback recording for the demo.</li>
</ul>

<h2 id="review">Review (filled in on 03/01)</h2>
<ul>
<li>Done:</li>
<li>Not delivered:</li>
<li>Retro (keep / change):</li>
</ul>
</article>

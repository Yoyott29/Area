<svelte:head>
  <title>Sprint 1 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-1-3011-0412">Sprint 1: 30/11 → 04/12</h1>
<p><strong>Goal:</strong> be ready for the mid-term: a working Docker demo (server + client + database), a validated architecture, and the skeletons of the real project started.
<strong>Meeting:</strong> Friday 04/12</p>
<blockquote>
<p>Codes: <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#task-codes">explanation</a>).</p>
</blockquote>
<h2 id="arthur-p-back-s">Arthur P (back end, S)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S1</strong>: ASP.NET server skeleton, with the OpenAPI document served (<a
  href="https://github.com/Yoyott29/Area/issues/2"
  rel="nofollow"
>#2</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S4</strong>: interfaces for services, actions and reactions + a registry that generates <code>about.json</code> (<a href="https://github.com/Yoyott29/Area/issues/5" rel="nofollow">#5</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>Archi</strong>: team meeting to validate the <a
  href="/developer/architecture"
>architecture</a> and the 3 <a href="/developer/decisions">decisions</a> (Proposed → Accepted)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>PR #11</strong>: get it reviewed and merge it</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Defense</strong>: prepare the "how AREA works" part</li>
</ul>
<h2 id="jb-flexible-f">JB (flexible, F)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S2</strong>: validate the <a href="/developer/database">database schema</a> and write the EF Core migrations (<a
  href="https://github.com/Yoyott29/Area/issues/3"
  rel="nofollow"
>#3</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>F1</strong>: CI (automatic build + tests on every PR) and removal of the R-Type leftovers (<code>auto-version.yml</code>, <code>deploy.yml</code>) <em>(done 06/12)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>F2</strong>: Docker Compose at the repository root (database, server, web) <em>(done 07/12)</em></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>F9</strong>: <code>/health</code> endpoint <em>(done 06/12)</em></li>
</ul>
<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>W1</strong>: Svelte web client skeleton (shared components, FR/EN) <em>(done 06/12)</em></li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Demo</strong>: test the demo button in a real browser</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Docs</strong>: review <a href="/developer/frontend">frontend.md</a> ("Team factor" section, static SvelteKit, Paraglide)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>GitHub</strong>: protect the <code>main</code> branch (PR required, 1 review)</li>
</ul>
<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>M1</strong>: install Flutter, test the demo on a real phone (APK built by Docker + TalkBack)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>Docs</strong>: record the APK size and build time in <a
  href="/developer/mobile"
>mobile.md</a></li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>M2</strong>: skeleton of the real Flutter app, with a "server address" screen</li>
</ul>
<h2 id="everyone">Everyone</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> Enable the hook: <code>git config core.hooksPath .githooks</code></li>
<li class="task-list-item"><input type="checkbox" disabled> Read <a
  href="https://github.com/Yoyott29/Area/blob/main/HOWTOCONTRIBUTE.md"
>HOWTOCONTRIBUTE.md</a>. Commit norm: <code>[A.PI] [branch] Feat: message</code> (capitalised type)</li>
<li class="task-list-item"><input type="checkbox" disabled> Review your own documentation in <a href="/developer/technical-choices">the technical choices</a></li>
<li class="task-list-item"><input type="checkbox" disabled> Rehearse the demo: <code>cd explorations && cp .env.example .env && docker compose up --build</code></li>
</ul>
<h2 id="review-filled-in-at-the-0412-meeting">Review (filled in at the 04/12 meeting)</h2>
<ul>
<li>Done: S1 and S4 (server skeleton, OpenAPI, node registry generating <code>about.json</code>), PR #11 merged, M1 and M2 (Flutter installed, release <code>.apk</code> on a real phone with TalkBack, app skeleton), APK size and build time recorded.</li>
<li>Carried over to sprint 2: S2, F1, F2, F9 and W1, all finished on 06–07/12; the architecture validation (ADRs accepted on 10/12); the "how AREA works" defense part, the demo button test, the front-end page review and the protection of <code>main</code>, still open.</li>
<li>Retro, what went well: the server skeleton, the OpenAPI document and the node registry were merged on 04/12, and the Flutter app was measured on a real phone with TalkBack, so the later sprints started from running code. The whole Docker stack and the CI came out two days after the meeting (06–07/12), through one branch per task.</li>
<li>Retro, what did not: five tasks (S2, F1, F2, F9, W1) crossed the meeting, and the checklist items that need no code (protect <code>main</code>, enable the hook, review the front-end page) were left open. The deployment workflow took five commits on 04/12 (three titled “added deployment workflow”, two “fixed deployment workflow”). The server skeleton exists twice in the history (<code>24bde04</code> and <code>f0b6f0f</code>, same title) because two members committed it on the same day. The commit norm was set to lowercase types and back to capitalised ones on 01/12 (<code>2c5148c</code>, <code>8a754c6</code>) and some commits of 30/11 and 01/12 do not follow it.</li>
<li>Retro, what we would change: keep the commit norm as it is and have everyone enable the existing hook; tick the checklist during the week instead of at the meeting; give the tasks that block the others (S2, F2) to the day they are needed, as sprint 2 did with “Monday” for S2.</li>
</ul>
</article>

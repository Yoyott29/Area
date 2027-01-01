<svelte:head>
  <title>Sprint 3 review - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-3-1412-1812">Sprint 3 review: 14/12 → 18/12</h1>
<p>Sprint 3 runs to <a href="/developer/sprint-03">03/01</a>; this page is the review of the week that followed Defense 2, written from the commits merged up to 14/12.</p>
<p><strong>Goal:</strong> finish what the Defense 2 left open: OAuth2 and Google sign-in on the clients, nodes that use the connection the user stored, and planning pages that say what happened.
<strong>Meeting:</strong> Friday 18/12</p>
<blockquote>
<p>Codes: <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#task-codes">explanation</a>).<br>
This page is written from the commit history up to 14/12 and the pull requests merged in it. Ticks are what is merged, not what is announced.</p>
</blockquote>

<h2 id="what-was-planned">What was planned</h2>
<p>The plan is the list carried over from the <a href="/developer/sprint-02#review-filled-in-at-the-1112-meeting">sprint 2 review</a>, plus S6 from the <a href="/developer/roadmap">roadmap</a>:</p>
<ul>
<li>the plan analysis (<a href="https://github.com/Yoyott29/Area/issues/47" rel="nofollow">#47</a>);</li>
<li>the web and mobile OAuth2 screens (W5, M7);</li>
<li>the Defense 2 preparation (<a href="https://github.com/Yoyott29/Area/issues/49" rel="nofollow">#49</a>);</li>
<li>merging <code>dev</code> into <code>main</code> so that a default clone gets the stack;</li>
<li>S6, OIDC login, which the roadmap placed in W2–W3.</li>
</ul>

<h2 id="arthur-p-back-s">Arthur P (back end, S)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S6</strong>: sign in through an identity provider with OpenID Connect, and “continue with Google” on the login and register pages (<code>1a704a4</code>, <code>dfd7de3</code>, merged on 14/12)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Nodes receive the connection the user stored (pull request #148, <code>engine-connections</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Swagger UI served on top of the OpenAPI document (<code>8a18623</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Server and mobile app moved under <code>src/</code>, every documented path updated (<code>39e2d47</code>, <code>d48c2fe</code>); <code>start.sh</code> removed, the stack starts with <code>docker compose</code> only (<code>ccf3bfa</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> The web session survives a reload in the same tab (<code>e38bf45</code>); the engine no longer logs every SQL query (<code>5be89a2</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Docs: install from a blank machine, database page, how the team shares tasks and handles disagreements, status of each additional feature</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Plan</strong>: updated roadmap + analysis of the changes since the Defense Plan (<a href="https://github.com/Yoyott29/Area/issues/47" rel="nofollow">#47</a>), in progress with the pages of this milestone</li>
</ul>

<h2 id="jb-flexible-f">JB (flexible, F)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> An offline OAuth2 provider for demos (<code>21e2c46</code>), removed again once Google was configured (<code>7183d01</code>), with Google taking <code>gmail</code> over from it instead of stopping the server (<code>c3c8627</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Docs: the database page describes the database as it runs, the token security page is on the deployed site, the README links the documentation site</li>
</ul>

<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>W5</strong>: OAuth2 on the web client (<code>2be2bdd</code>, merged on 14/12)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <code>dev</code> merged into <code>main</code> (<code>a945c44</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> The workflow gets an ELSE condition (<code>90fc841</code>) and can be modified after it is saved (<code>980252d</code>); the PATCH contract was regenerated and the edit is tested (<code>0ee77fc</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Accessibility colours (<code>a57dd21</code>) and a web demo for the MVP (<code>f08cfec</code>)</li>
</ul>

<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> The app switches between French and English (<code>6fc653d</code>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> Docs: mobile README and demo script reworked, progress page added (<code>93d9eed</code>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <em>Bonus</em> <strong>M7</strong>: services screen, OAuth2 connection (<a href="https://github.com/Yoyott29/Area/issues/58" rel="nofollow">#58</a>)</li>
</ul>

<h2 id="everyone">Everyone</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>Defense:</strong> Defense 2 preparation (<a href="https://github.com/Yoyott29/Area/issues/49" rel="nofollow">#49</a>); the history shows no commit for it, the additional features page gives 14/12 as the date of the Defense 2</li>
</ul>

<h2 id="what-slipped-and-why">What slipped and why</h2>
<ul>
<li><strong>M7, mobile OAuth2 screen:</strong> no commit in the history. It was a bonus task in sprint 2, and the mobile commits of the sprint went to the language switch, the look of the web client, the error messages and the demo script. The server side (PKCE flow, <code>ecd517d</code>) is merged.</li>
<li><strong>SEC-AUTH:</strong> only part of it exists. PKCE protects the connection flow and the sign-in with Google is merged; rate limits and the redirect allow list are not (<a href="/developer/additional-features">additional features</a>).</li>
<li><strong>ENG-RETRY:</strong> transient trigger failures are retried and each event key runs once, but replaying a failed run is not served yet.</li>
<li><strong>Drive and Calendar connectors:</strong> not started. The server registers 5 services, 3 actions and 4 reactions, below the 10 actions plus reactions the subject asks for.</li>
<li><strong>Plan analysis (#47):</strong> still open at the end of sprint 2; the roadmap still described the plan from before 08/12 and is updated with this milestone. The analysis is in <a href="/developer/plan-changes">changes since the plan</a>.</li>
</ul>

<h2 id="review-state-on-1412">Review (state on 14/12, completed at the 18/12 meeting)</h2>
<ul>
<li>Done: S6 and W5 merged, nodes use the user's stored connection, <code>dev</code> merged into <code>main</code>, workflow edits and the ELSE condition, French and English on mobile, documentation aligned with the <code>src/</code> layout.</li>
<li>Still open: M7, the Defense 2 preparation item, the plan analysis, Drive and Calendar, the rest of SEC-AUTH and the replay of failed runs.</li>
<li>Retro (keep / change): written at the 18/12 meeting; the sprint 1 and 2 retros above are the starting point.</li>
</ul>
</article>

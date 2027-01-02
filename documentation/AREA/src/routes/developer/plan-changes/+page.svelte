<svelte:head>
  <title>Changes since the plan - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="changes-since-the-plan">Changes since the plan</h1>
<p>What changed between the plan milestone and <code>55614f4</code> (26/12/2026), with the evidence in the repository and the cost. The <a href="/developer/roadmap">roadmap</a> holds the task list.</p>

<h2 id="range">Range and totals</h2>
<p>We found no tag or note in the files that names the plan milestone commit. We take <code>2bcdfdb</code> (30/11/2026, “simplify plan docs, add feature selection and 4-role roadmap”): the last change to the content of the plan before 01/12, the date of the <a href="/developer/architecture">architecture page</a> that answers the questions of the Plan defense. This is our reading of the history, not a recorded fact. The one later edit of the plan file before it was removed, <code>5da0f27</code> (01/12), replaced one line about the sprint method.</p>
<pre><code>git log --date=short --format='%H %ad %s' -- docs/planning/roadmap.md
  87920aaf8a4aa79581da62deb34cef0b79fdb7ed 2026-12-04   (file removed)
  5da0f274cbfb0635849a31781b027fc0242aac29 2026-12-01
  2bcdfdbdbb6159018dd9a45826810a36f0727934 2026-11-30
  1eb7acec10ccccbd5aed7c2a99e7ccb41194bb24 2026-11-29

git log --oneline 2bcdfdb..HEAD | wc -l
  257
git diff --shortstat 2bcdfdb HEAD
  464 files changed, 58158 insertions(+), 401 deletions(-)
git log --oneline 4d9b025..HEAD | wc -l     (since the workflow change was recorded)
  188
git diff --shortstat 4d9b025 HEAD
  407 files changed, 38354 insertions(+), 2403 deletions(-)</code></pre>
<p>HEAD was <code>55614f4</code> when these ran. Line counts include documentation and generated files: they measure size, not effort. The costs below are the size of a commit (<code>git show --shortstat</code>) or what was given up.</p>

<h2 id="workflow">1. The MVP workflow</h2>
<p><strong>What changed (decided 08/12, landed).</strong> Plan: a new GitHub issue; if it has the label <code>bug</code>, notify Discord and Gmail, otherwise Discord only. Shipped: a new GitHub issue notifies Discord through a webhook, plus an ntfy push when the title contains <code>urgent</code>. This removes the Gmail connection from the MVP demo, so that demo no longer depends on OAuth2.</p>
<p><strong>Evidence.</strong></p>
<ul>
<li>Plan: <code>git show 2bcdfdb:docs/planning/roadmap.md</code>. Record of the decision: <code>4d9b025</code> (08/12).</li>
<li>The condition and both branches: <code>src/mobile/create_demo_workflow.py</code>. The condition is <code>trigger.title</code> contains <code>urgent</code>; Then runs <code>discord.send_webhook_message</code> and <code>ntfy.send_notification</code>; Else runs <code>discord.send_webhook_message</code>.</li>
<li>The push: <code>src/server/src/Area.Connectors.Ntfy/SendNotificationReaction.cs</code> publishes a message to a topic and asks for no account or token. It does not test for <code>urgent</code>: the condition belongs to the workflow.</li>
<li>No GitHub connection is needed: <code>src/server/src/Area.Connectors.GitHub/GitHubCredential.cs</code> falls back to <code>GITHUB_TOKEN</code> or to anonymous calls.</li>
</ul>
<p><strong>Tasks moved after it.</strong> F4 (OAuth2 connection and token storage), F10 (Gmail connector) and the account confirmation part of S3 moved after the Defense 2 (<a href="/developer/sprint-02">sprint 2</a>).</p>
<p><strong>Cost.</strong> The MVP demo shows no OAuth2 and no Gmail. A connector had to be added (F16, <code>33a998a</code>: 13 files, 517 insertions).</p>
<p><strong>Limits.</strong> The web demo script (<code>src/web-client/DEMO.md</code>) puts both reactions under Then, so there a non-urgent issue sends nothing, unlike the mobile script. The four-reaction example <code>src/server/examples/demo-bug-triage.json</code> (added on 21/12) tests the label <code>bug</code> and uses <code>gmail.send_email</code>: showing it needs OAuth2.</p>

<h2 id="tasks-added">2. Tasks added to sprint 2</h2>
<p><strong>What changed.</strong> S12 (CORS policy), W11 (real web client in Docker Compose), W12 (ADRs to Accepted) and F16 (ntfy) were added.</p>
<p><strong>Evidence.</strong> <code>14b0e9a</code> (S12, W11, W12), <code>33a998a</code> (ntfy), <a href="/developer/sprint-02">sprint 2</a> (all four ticked).</p>
<p><strong>Cost.</strong> Four more tasks in a one-week sprint. The plan analysis (#47), already in that sprint, was carried over to sprint 3.</p>

<h2 id="ahead">3. OAuth2, token encryption and Gmail came back early</h2>
<p><strong>What changed.</strong> F4, F11 and F10, not needed for the Defense 2, were still built on 12/12.</p>
<p><strong>Evidence.</strong> <code>ecd517d</code> (OAuth2 with PKCE), <code>c551794</code> (encryption), <code>a9dc3ae</code> (Gmail).</p>
<p><strong>Cost.</strong> The Gmail connector alone is 15 files and 925 insertions. The client screens did not come with the server work: the mobile one (M7) is still missing, nothing under <code>src/mobile/lib</code> calls <code>/connections</code>.</p>

<h2 id="scope">4. Final scope: 10 services</h2>
<p><strong>What changed (decided 16/12, not done).</strong> The plan aimed at 6 services. Sprint 3 aims at 10 and drops the Code step and the data / logic utility nodes. Drive and Calendar, named in the plan, are no longer decided in advance.</p>
<p><strong>Evidence.</strong> <code>6e35e1b</code> and <a href="/developer/sprint-03">sprint 3</a>. In the current tree, <code>src/server/src/Area.Api/Program.cs</code> registers 6 services: Timer, GitHub, Discord, ntfy, Gmail and Notion. Their node types give 6 actions and 7 reactions (A + R = 13); GitHub, Gmail and Notion are OAuth2. There is no Drive or Calendar connector.</p>
<p><strong>Cost.</strong> 4 services are missing to reach 10. For scale, the Notion connector took 19 files and 1223 insertions (<code>76e2da9</code>).</p>

<h2 id="catalogue">5. A second component for the first services</h2>
<p><strong>What changed.</strong> Timer (every day at a time), GitHub (new pull request), Discord (embed) and ntfy (priority notification) each gained a node.</p>
<p><strong>Evidence.</strong> <code>efad6f2</code> (15/12).</p>
<p><strong>Cost.</strong> 27 files, 1108 insertions, 185 deletions.</p>

<h2 id="hardening">6. Confirmation, retries and sign-in hardening on the server</h2>
<p><strong>What changed.</strong> Accounts are confirmed by mail, failed reactions are retried and failed runs can be replayed, sign-in is rate limited and return pages are on an allow list.</p>
<p><strong>Evidence.</strong> <code>19c6d40</code>, <code>ab40036</code>, <code>e50aab2</code>; <code>documentation/security/sign-in-evidence.md</code>.</p>
<p><strong>Cost.</strong> 11 files and 497 insertions; 10 files, 356 insertions and 113 deletions; 16 files and 1233 insertions. The stack also gained a local Mailpit.</p>

<h2 id="still-old">Pages that still show the plan workflow</h2>
<p>The <a href="/developer/database">database model</a> still presents “label bug → Discord + Gmail” as the MVP example. The <a href="/developer/architecture">architecture page</a> uses the label <code>bug</code> with Discord and ntfy as its example and demo script, and mentions the <code>urgent</code> variant. Neither was changed with this page.</p>
</article>

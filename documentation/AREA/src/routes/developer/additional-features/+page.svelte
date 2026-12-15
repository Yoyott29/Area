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
<tr><td>SEC-CRYPTO</td><td>2</td><td>Shown</td><td>OAuth tokens are encrypted with AES-256-GCM before they reach the database; the key (<code>TOKEN_ENCRYPTION_KEY</code>) lives outside the repository. Evidence note: <code>documentation/security/token-encryption-evidence.md</code>, next to the description in <code>token-encryption.md</code>.</td></tr>
<tr><td>SYS-HEALTH</td><td>1</td><td>Shown</td><td><code>GET /health</code> probes the database (a real query), the identity providers (does the token endpoint answer, 0.4-second budget, answer kept 30 seconds) and the hook scheduler (a pass finished in the last three ticks) side by side, each with its own status and duration, and answers in under one second: <code>docker compose stop db</code>, then <code>curl localhost:8080/health</code> answers <code>503</code> with <code>"database":&#123;"status":"down",...&#125;</code>. An unreachable identity provider is <code>degraded</code> and the answer stays <code>200</code>.</td></tr>
<tr><td>SEC-DEPS</td><td>1</td><td>Shown (web client)</td><td>The CI runs <code>npm audit --audit-level=high</code> on the web client and fails the pull request on a high vulnerability. The server and the mobile app have no scan of their own: the .NET SDK's restore audit fails a server build on a high-severity package, but it is not a configured control. Evidence note: <code>documentation/security/dependency-scan-evidence.md</code>.</td></tr>
<tr><td>ENG-ADR</td><td>1</td><td>Shown</td><td>The three decision records (connectors, workflow storage, engine) are Accepted.</td></tr>
<tr><td>ENG-RETRY</td><td>2</td><td>In progress</td><td>Transient trigger failures are retried with growing delays, then the run ends in <code>dead_letter</code>; each event key runs once. A dead letter is listed, read with its failed step and replayed through the API and the web history, and the replay runs each reaction at most once. Reaction steps are not retried yet: a failed reaction ends the run <code>failed</code>.</td></tr>
<tr><td>SEC-AUTH</td><td>2</td><td>Not started</td><td>PKCE already protects the OAuth2 connection flow; the login with an external provider, rate limits and the redirect allow list remain.</td></tr>
</tbody>
</table>
<p>Shown at the Defense 2: <strong>7 points out of 11</strong> (ENG-EXT, SEC-CRYPTO, SYS-HEALTH, SEC-DEPS, ENG-ADR), above the third required.</p>
<h2 id="watch-out">Watch out</h2>
<ul>
<li>Each SEC feature needs an evidence note: attack, reproduction, protection, result, limits.</li>
<li>ENG-RETRY: plan how to avoid duplicate effects in the engine from week 2.</li>
<li>SEC-AUTH: must be tested on the mobile login early.</li>
</ul>
</article>

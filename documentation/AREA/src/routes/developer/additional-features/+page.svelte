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
<h2 id="watch-out">Watch out</h2>
<ul>
<li>Each SEC feature needs an evidence note: attack, reproduction, protection, result, limits.</li>
<li>ENG-RETRY: plan how to avoid duplicate effects in the engine from week 2.</li>
<li>SEC-AUTH: must be tested on the mobile login early.</li>
</ul>
</article>

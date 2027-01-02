<svelte:head>
  <title>Catalogue size (ADR 06) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="06---the-catalogue-stops-at-ten-services">06 - The catalogue stops at 10 services</h1>
<ul>
<li><strong>Status:</strong> Accepted</li>
<li><strong>Date:</strong> 2027-01-01</li>
<li><strong>Accepted on:</strong> 2026-12-16</li>
<li><strong>See also:</strong> <a href="/developer/sprint-03">Sprint 3</a>, <a href="/developer/adr-connectors">01</a></li>
</ul>
<p><strong>Decided, not fully landed:</strong> on 2027-01-01 the code registers 6 services, not 10.</p>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>It sets how much is built and what has to be shown live.</p>
<h2 id="context">Context</h2>
<p>Sprint 3 records the change of 16/12 (commit <code>6e35e1b</code>, “plan sprint 3 until 03/01 with the reduced scope and the subject checklist”): a much larger catalogue built outside the product stays out of it. This record relies on the page for that catalogue; its size was not checked here.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Bring in the larger catalogue.</strong></li>
<li><strong>Stop at 10 services</strong>, each finished and observable.</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Option 2. At least 5 of the 10 on OAuth2, each with at least 2 components. The Code step and the data / logic utility nodes are dropped (<a href="/developer/sprint-03">Sprint 3</a>).</p>
<p>State of the code (<code>Area.Api/Program.cs</code> and each connector): Timer, GitHub, Discord, ntfy, Gmail, Notion. That is 13 actions and reactions; 3 services use OAuth2 (GitHub, Gmail, Notion).</p>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>Fewer connectors to finish, document and demonstrate.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>Work already done outside the product is not used.</li>
<li>4 services and 2 OAuth2 services are still missing against the target.</li>
</ul>
<h2 id="what-the-product-would-look-like-under-the-rejected-options">What the product would look like under the rejected options</h2>
<ul>
<li><strong>Larger catalogue:</strong> more services listed in <code>about.json</code>, each to be connectable from both clients and demonstrated.</li>
</ul>
</article>

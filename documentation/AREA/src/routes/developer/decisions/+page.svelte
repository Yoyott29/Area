<svelte:head>
  <title>Decision records - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="decisions">Decisions</h1>
<p>One page per important technical decision: the problem, the options we compared, what we picked and what it costs us. (These are often called “ADRs”, Architecture Decision Records; one of our additional features, ENG-ADR, asks for 3 of them.) Once a decision is accepted we do not rewrite it: if we change our mind, we add a new page that replaces it.</p>
<table>
<thead>
<tr>
<th>#</th>
<th>Decision</th>
<th>Status</th>
<th>Date</th>
<th>Accepted on</th>
</tr>
</thead>
<tbody>
<tr>
<td><a href="/developer/adr-connectors">01</a></td>
<td>How we add services (connectors)</td>
<td>Accepted</td>
<td>2026-12-01</td>
<td>2026-12-10</td>
</tr>
<tr>
<td><a href="/developer/adr-workflow-storage">02</a></td>
<td>How a workflow is stored</td>
<td>Superseded by 07</td>
<td>2026-12-01</td>
<td>2026-12-10</td>
</tr>
<tr>
<td><a href="/developer/adr-engine">03</a></td>
<td>How the engine detects and runs events</td>
<td>Superseded by 04</td>
<td>2026-12-01</td>
<td>2026-12-10</td>
</tr>
<tr>
<td><a href="/developer/adr-engine-graph">04</a></td>
<td>How the engine detects events and runs a workflow</td>
<td>Proposed</td>
<td>2027-01-01</td>
<td>-</td>
</tr>
<tr>
<td><a href="/developer/adr-builder-form">05</a></td>
<td>The form of the workflow builder</td>
<td>Proposed</td>
<td>2027-01-01</td>
<td>-</td>
</tr>
<tr>
<td><a href="/developer/adr-catalogue">06</a></td>
<td>The catalogue stops at 10 services (not fully landed)</td>
<td>Accepted</td>
<td>2027-01-01</td>
<td>2026-12-16</td>
</tr>
<tr>
<td><a href="/developer/adr-workflow-storage-validation">07</a></td>
<td>How a workflow is stored and checked</td>
<td>Proposed</td>
<td>2027-01-01</td>
<td>-</td>
</tr>
</tbody>
</table>
<p>Status values: Proposed, Accepted, Rejected, Deprecated, Superseded by NN.</p>
<h2 id="how-to-read-a-decision">How to read a decision</h2>
<table>
<thead>
<tr>
<th>Part</th>
<th>What it says</th>
<th>Why it is there</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Status</strong></td>
<td><code>Proposed</code> (written, not yet agreed), <code>Accepted</code> (agreed by the team), <code>Superseded by NN</code> (replaced)</td>
<td>Required by ENG-ADR: records carry a status</td>
</tr>
<tr>
<td><strong>Date</strong></td>
<td>When the decision was written; accepted records also show when their status was set to Accepted</td>
<td>Required by ENG-ADR: records are dated</td>
</tr>
<tr>
<td><strong>See also</strong></td>
<td>Where the decision is explained in detail</td>
<td>Navigation only</td>
</tr>
<tr>
<td><strong>Why this decision matters</strong></td>
<td>Why this choice is important enough to be written down (hard to change later, affects everyone)</td>
<td>Required by ENG-ADR: “each saying why it deserved a record”</td>
</tr>
<tr>
<td><strong>Context</strong></td>
<td>The problem we had</td>
<td></td>
</tr>
<tr>
<td><strong>Considered options</strong></td>
<td>The real alternatives</td>
<td>Required: “real alternatives”</td>
</tr>
<tr>
<td><strong>Decision</strong></td>
<td>What we picked</td>
<td></td>
</tr>
<tr>
<td><strong>Consequences</strong></td>
<td>What it costs us, not only what it gives</td>
<td>Required: “accepted consequences”</td>
</tr>
<tr>
<td><strong>What the product would look like under the rejected options</strong></td>
<td>Concretely, what changes if we had chosen otherwise</td>
<td>Required: any member must be able to answer this if the evaluator picks a rejected option</td>
</tr>
</tbody>
</table>
<h2 id="writing-a-new-one">Writing a new one</h2>
<ol>
<li>Copy the closest record page (for example <code>adr-engine/+page.svelte</code>) to <code>adr-short-name/+page.svelte</code> next to it, and number it in its title (e.g. 04).</li>
<li>Fill every section. “Negative consequences” may not be empty.</li>
<li>Open a pull request; the team reviews; set the status to Accepted when merged.</li>
<li>Add it to the table above and to the list in <code>src/lib/pages.js</code>, otherwise the menu does not show it.</li>
</ol>
</article>

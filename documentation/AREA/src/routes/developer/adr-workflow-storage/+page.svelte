<svelte:head>
  <title>Workflow storage (ADR 02) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="02---how-a-workflow-is-stored">02 - How a workflow is stored</h1>
<ul>
<li><strong>Status:</strong> Superseded by <a href="/developer/adr-workflow-storage-validation">07</a></li>
<li><strong>Superseded on:</strong> 2027-01-01</li>
<li><strong>Date:</strong> 2026-12-01</li>
<li><strong>Accepted on:</strong> 2026-12-10</li>
<li><strong>See also:</strong> <a
  href="/developer/architecture#5-how-a-users-area-is-stored"
>area.md section 5</a>, <a href="/developer/persistence">persistence.md</a>, <a href="/developer/adr-connectors">01</a></li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>The workflow format is the contract between the web builder, the API, the validator and the engine, and it is what the jury asked about (“JSON?”). It also decides how hard save-time validation, versioning and a future export feature are.</p>
<h2 id="context">Context</h2>
<p>A workflow is one trigger, reactions, at most one condition with two branches that never merge. Each node type has its own parameters (a repository for GitHub, a recipient for Gmail). A workflow is always loaded and saved as a whole, is small (fewer than ~25 nodes), and the scheduler must quickly find the enabled workflows whose trigger is due.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Fully relational:</strong> <code>areas</code>, <code>area_nodes (position, branch, type)</code>, <code>area_node_params (key, value)</code>.</li>
<li><strong>One jsonb document</strong> per workflow, nothing else.</li>
<li><strong>Hybrid:</strong> the graph in <code>areas.definition jsonb</code>; scheduler fields (<code>enabled</code>, <code>trigger_type</code>, <code>poll_interval_seconds</code>, <code>next_poll_at</code>, <code>trigger_state</code>) as real, indexed columns. Executions (<code>runs</code>, <code>run_steps</code>) relational.</li>
</ol>
<p>For the shape of the document: a generic graph (<code>nodes</code> + <code>edges</code>) versus a <strong>structured</strong> document (<code>trigger</code>, <code>steps[]</code>, <code>condition?</code>, <code>then[]</code>, <code>else[]</code>).</p>
<h2 id="decision">Decision</h2>
<p>Option 3 (hybrid), with the <strong>structured</strong> document shape, <code>schemaVersion: 1</code>, validated on save by a JSON Schema (<a
  href="https://github.com/Yoyott29/Area/blob/main/explorations/area-format/workflow.schema.json"
>workflow.schema.json</a>) plus a C# semantic validator (node types, params, references, connections). Empty branches are valid and end the run.</p>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>The API body, the stored row and the engine input are the same JSON: no mapping layer.</li>
<li>The structured shape makes forbidden workflows (nested conditions, merging branches, cycles) impossible to express, so the validator has less to check.</li>
<li>Different parameter shapes per node type need no EAV table.</li>
<li>Versioning is a field; exporting a workflow (ENG-TEMPLATES, if ever chosen) is copying the document.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>No foreign keys inside the graph: integrity of references is enforced by our validator only, so it must be well tested.</li>
<li>Queries such as “all workflows that use Gmail” need jsonb operators (rare, admin-only).</li>
<li>A future format change needs a C# migration function per version, applied on load.</li>
<li>The structured shape does not extend to nested conditions; if these bounds were lifted we would need a v2 graph format.</li>
</ul>
<h2
  id="what-the-product-would-look-like-under-the-rejected-options"
>What the product would look like under the rejected options</h2>
<ul>
<li><strong>Fully relational:</strong> saving a workflow = delete and reinsert its nodes and params in a transaction; params stored as text and parsed back; the builder JSON converted to rows and back on every request.</li>
<li><strong>Generic graph:</strong> the document has <code>nodes[]</code> and <code>edges[]</code>; the validator must detect cycles, merges, nested conditions and unreachable nodes; the builder must compute layouts. More freedom we are not allowed to use.</li>
</ul>
</article>

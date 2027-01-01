<svelte:head>
  <title>Builder form (ADR 05) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="05---the-form-of-the-workflow-builder">05 - The form of the workflow builder</h1>
<ul>
<li><strong>Status:</strong> Proposed</li>
<li><strong>Date:</strong> 2027-01-01</li>
<li><strong>See also:</strong> <a href="/developer/adr-engine-graph">04</a>, <a href="/developer/sprint-03">Sprint 3</a> (W16), <a href="/developer/technical-choices">technical choices</a></li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>The builder is the only place a user creates a workflow: Sprint 3 makes it web only. Two forms of it must save documents the same server accepts.</p>
<h2 id="context">Context</h2>
<p>Sprint 3 asks for a simple builder <em>and</em> a canvas, with Else in both (task W16). <strong>Only the simple one is in this code:</strong> the route <code>/builder</code> (<code>src/web-client/src/routes/builder/+page.svelte</code>) shows <code>WorkflowBuilder.svelte</code>, a stepped form (When, Only if, Then, and Else when a condition is on). The technical choices page still says “a wizard, not a canvas”, because a drag-and-drop canvas is much harder to make accessible.</p>
<p>A canvas exists in commit <code>d9e9a49</code> (“keep the web, engine and connectors overhaul as a local copy”): <code>lib/canvas/CanvasEditor.svelte</code> beside <code>lib/workflow/SimpleBuilder.svelte</code>. Those files are not in this code.</p>
<p>The two shapes differ:</p>
<ul>
<li><strong>Shipped form</strong> (<code>lib/workflows/workflow.js</code>): <code>&#123; schemaVersion: 1, trigger, steps, condition?, then?, else? &#125;</code>. Ids are <code>trigger</code>, <code>condition</code>, <code>reaction_N</code>, <code>else_reaction_N</code>. With a condition, <code>steps</code> is empty.</li>
<li><strong>Commit <code>d9e9a49</code></strong> (<code>lib/workflow/simple.js</code>): <code>&#123; schemaVersion: 2, settings, nodes, edges &#125;</code>. Nodes carry a <code>position</code>, edges carry the <code>branch</code>. Its <code>defToSimple</code> refuses a graph the simple form cannot show, with reason <code>conditions</code>, <code>merge</code> or <code>shape</code>.</li>
</ul>
<p>The ids were extended, not renamed: <code>reaction_N</code> dates from the first wizard (<code>2fc7949</code>), <code>else_reaction_N</code> from <code>90fc841</code>.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Stepped form only.</strong></li>
<li><strong>Canvas only.</strong></li>
<li><strong>Both</strong>, a simple form and a canvas.</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Proposed: option 3, as Sprint 3 plans it, with both forms saving the version 1 document. Today only the stepped form is delivered. The server refuses any other <code>schemaVersion</code> (<code>WorkflowValidator.cs</code>), so the canvas of <code>d9e9a49</code> cannot be brought in unchanged.</p>
<p>The current shape is pinned by <code>src/web-client/tests/workflow.test.js</code>: “builds the version 1 workflow shape without an optional condition” and “places conditional false-branch reactions in else with unique node ids”.</p>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>The form is made of labelled fields, and a canvas can be added without a storage change if it writes version 1.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>Two editors to keep in step, and to translate and check for accessibility.</li>
<li>The stepped form writes no reaction before the condition. Opening a workflow that has both <code>steps</code> and a condition loads only <code>then</code> and <code>else</code> (<code>loadWorkflowIntoBuilder</code>), so saving it drops those steps.</li>
</ul>
<h2 id="what-the-product-would-look-like-under-the-rejected-options">What the product would look like under the rejected options</h2>
<ul>
<li><strong>Stepped form only:</strong> what this code delivers; W16 is not met.</li>
<li><strong>Canvas only:</strong> a free layout of nodes, with positions to store and a harder keyboard and screen reader path (as the technical choices page says).</li>
</ul>
</article>

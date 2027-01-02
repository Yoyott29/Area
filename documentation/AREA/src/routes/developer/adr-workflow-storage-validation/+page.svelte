<svelte:head>
  <title>Workflow storage (ADR 07) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="07---how-a-workflow-is-stored-and-checked">07 - How a workflow is stored and checked</h1>
<ul>
<li><strong>Status:</strong> Proposed</li>
<li><strong>Date:</strong> 2027-01-01</li>
<li><strong>Supersedes:</strong> <a href="/developer/adr-workflow-storage">02</a></li>
<li><strong>See also:</strong> <a href="/developer/adr-engine-graph">04</a></li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>The stored document is the contract between the builder, the API, the validator and the engine.</p>
<h2 id="context">Context</h2>
<p>Record 02 says a workflow is validated on save by a JSON Schema plus a C# validator that checks node types, params, references and connections. The save routes call only <code>WorkflowValidator</code> (<code>Area.Api/Endpoints/AreaEndpoints.cs</code>): the server does not apply <code>workflow.schema.json</code>, and the validator does not check connections.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Apply the JSON Schema on save</strong>, then the C# validator.</li>
<li><strong>C# validator only</strong>; the schema file describes the format.</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Option 2, which is what the code does. Storage is unchanged from record 02: the document in a <code>jsonb</code> column, <code>schemaVersion: 1</code> (<code>Area.Infrastructure/AreaDb.cs</code>, test <code>src/server/tests/Area.Core.Tests/WorkflowValidatorTests.cs</code>), scheduler fields set as columns on save (<code>AreaEndpoints.cs</code>).</p>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>One validator, with stable error codes and the path of the wrong field.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>The schema file and the validator can drift: the schema limits a list to 20 items, the validator does not.</li>
<li>A missing connection is not reported on save.</li>
</ul>
<h2 id="what-the-product-would-look-like-under-the-rejected-options">What the product would look like under the rejected options</h2>
<ul>
<li><strong>Schema on save:</strong> the limits of the schema file would be refused on save, with a second source of error messages to translate.</li>
</ul>
</article>

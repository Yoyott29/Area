<svelte:head>
  <title>Connectors (ADR 01) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1
  id="01---how-we-add-services-connectors"
>01 - How we add services (connectors)</h1>
<ul>
<li><strong>Status:</strong> Accepted</li>
<li><strong>Date:</strong> 2026-12-01</li>
<li><strong>Accepted on:</strong> 2026-12-10</li>
<li><strong>See also:</strong> <a
  href="/developer/architecture#4-how-services-actions-and-reactions-are-defined"
>area.md section 4</a>, ENG-EXT</li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>It decides how every service, action and reaction is added for the rest of the project, what <code>about.json</code> is built from, and whether ENG-EXT (“add a connector without touching the engine”) can be demonstrated. Changing it later means rewriting every connector.</p>
<h2 id="context">Context</h2>
<p>We will write 6 services and 12 actions/reactions, by several people in parallel. Each node type needs: a stable id, a description, a parameter schema (for the builder form and save-time validation), a declared list of published keys (for <code>&#123;&#123; references &#125;&#125;</code>), and the code that calls the third-party API. The code part is C# whatever we choose. The question is where the <em>description</em> lives.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Static manifest files</strong> (<code>services/github.json</code>) loaded at startup, pointing to C# handler classes by name.</li>
<li><strong>Code-first:</strong> C# records for params and outputs, a class per node implementing a common interface, registered with <code>services.AddNode&lt;T&gt;()</code>; <code>about.json</code> and JSON Schemas generated from the registry.</li>
<li><strong>Database catalogue</strong> filled by an admin screen, handlers looked up by a key column.</li>
<li><strong>Hybrid:</strong> option 2 plus resource files for translated descriptions.</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Option 2, <strong>code-first registry</strong>, with option 4 as the planned evolution if server-side translation becomes necessary.</p>
<ul>
<li>Contracts live in <code>Area.Abstractions</code> (<code>INodeType</code>, <code>ITriggerNode</code>, <code>IReactionNode</code>); connectors reference only this project.</li>
<li>Each connector exposes one <code>AddXxxConnector()</code> extension; <code>Program.cs</code> calls it. No assembly scanning, no plugin loading.</li>
<li><code>NodeRegistry</code> checks at startup: unique ids, known service prefix, schema generation works. Fails fast.</li>
</ul>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>One source of truth: the compiler catches a renamed parameter; outputs declared in <code>about.json</code> are exactly what the handler returns.</li>
<li>ENG-EXT is structural: a new node is one file + one registration line; the engine, validator, database and clients are untouched.</li>
<li>A single unit test can walk the registry and check every node (description, schema, outputs).</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>No hot reload: changing a description or adding a node needs a rebuild and a redeploy. Acceptable with Docker Compose.</li>
<li>Non-developers cannot add or edit a service. Not a need for this project.</li>
<li>We write ~150 lines of base classes (typed <code>Reaction&lt;TParams, TOutput&gt;</code>, schema generation) before the first connector.</li>
</ul>
<h2
  id="what-the-product-would-look-like-under-the-rejected-options"
>What the product would look like under the rejected options</h2>
<ul>
<li><strong>Manifest files:</strong> a <code>services/</code> folder of JSON next to the C# classes; a startup check comparing both; bugs when one side is edited alone. Descriptions editable without recompiling.</li>
<li><strong>Database catalogue:</strong> an admin page listing services with toggles; seed migrations for every node; <code>about.json</code> from SQL. Rejected <em>for this project</em> because behaviour still needs code, so we would maintain two catalogues and an admin UI we do not need.</li>
</ul>
</article>

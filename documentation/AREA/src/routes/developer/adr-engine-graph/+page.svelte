<svelte:head>
  <title>Engine graph (ADR 04) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="04---how-the-engine-runs-a-workflow">04 - How the engine detects events and runs a workflow</h1>
<ul>
<li><strong>Status:</strong> Proposed</li>
<li><strong>Date:</strong> 2027-01-01</li>
<li><strong>Supersedes:</strong> <a href="/developer/adr-engine">03</a></li>
<li><strong>See also:</strong> <a href="/developer/adr-workflow-storage-validation">07</a></li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>It fixes what a workflow can do when it runs. The web builder, the validator and the engine all depend on these limits.</p>
<h2 id="context">Context</h2>
<p>Record 03 stops at the trigger and calls executing the reactions “the next step”. The code now executes them (<code>src/server/src/Area.Engine/Runs/ReactionExecutor.cs</code>, commit <code>ae60d01</code> “execute steps, condition and both branches of a definition”). Record 03 also says a Discord reaction with an unknown outcome is not retried automatically. The code retries it: <code>Area.Connectors.Discord/DiscordWebhook.cs</code> throws a <code>TransientNodeException</code> on a timeout, and its comment says the message can then appear twice.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Linear list</strong> of reactions only.</li>
<li><strong>Structured document:</strong> <code>steps</code>, then one optional <code>condition</code> with <code>then</code> and <code>else</code>.</li>
<li><strong>Generic graph</strong> of <code>nodes</code> and <code>edges</code> (rejected in record 02; a version 2 graph of this kind appears in commit <code>d9e9a49</code>, whose files are not in this code).</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Option 2. The engine runs <code>steps</code> in order, evaluates the condition, then runs the branch it picked (<code>ReactionExecutor.RunAsync</code>). Test: <code>Steps_run_in_order_before_the_condition_and_the_condition_can_read_them</code> (<code>ReactionWorkerTests.cs</code>).</p>
<p>Limits, with where each one is enforced:</p>
<ul>
<li><strong>One condition per workflow</strong> (not one per step): <code>ReactionPlan</code> has a single <code>Condition?</code> property (<code>Runs/ReactionPlan.cs</code>).</li>
<li><strong>Not nested:</strong> <code>Then</code> and <code>Else</code> are lists of <code>ReactionNode</code>, which has no branches. No connector registers <code>core.condition</code>, so one placed in a branch is refused on save as an unknown node type (<code>Area.Core/Workflows/WorkflowValidator.cs</code>).</li>
<li><strong>A branch ends the workflow:</strong> <code>RunAsync</code> returns the result of the branch; nothing runs after it. An empty branch succeeds (test <code>An_empty_branch_ends_the_run_cleanly_after_the_condition</code>).</li>
<li><strong>Both branches must be present</strong> with a condition, possibly empty (test <code>A_condition_without_else_is_rejected_and_the_message_says_so</code>, <code>ReactionPlanTests.cs</code>).</li>
<li><strong>At most 20 reactions per list</strong>, checked when the run reads the definition (<code>ReactionPlan.ReadList</code>).</li>
<li><strong>A condition that cannot be evaluated</strong> fails its step and runs neither branch (test <code>A_condition_that_cannot_be_evaluated_fails_its_step_and_runs_neither_branch</code>).</li>
</ul>
<p>Kept from record 03:</p>
<ul>
<li>Polling, not webhooks: <code>HookScheduler</code> claims each due tick and never calls a third party (<code>Scheduling/HookScheduler.cs</code>).</li>
<li>PostgreSQL is the queue (<code>FOR UPDATE SKIP LOCKED</code>) and events are deduplicated with <code>ON CONFLICT DO NOTHING</code> on <code>seen_events</code> (<code>Runs/RunQueue.cs</code>). One run acts on one event (<code>Runs/RunWorker.cs</code>).</li>
<li>4 attempts, 5 s base delay, factor 3, by default (<code>EngineOptions.cs</code>, <code>Runs/RetryPolicy.cs</code>). A retry skips the steps that already succeeded (<code>ReactionExecutor.RunListAsync</code>).</li>
<li>Record 03 also says a trigger with history stores a cursor on its first poll and fires for nothing. This record keeps that rule and did not check it again.</li>
</ul>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>A run takes one known path, and each node that runs has its own step row.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>No second condition and no join after the branches; common work must be repeated in both branches or placed in <code>steps</code>.</li>
<li>The save-time validator does not check the 20-reaction limit or the node id pattern that <code>ReactionPlan</code> checks, so a workflow can be saved and then fail with <code>invalid_definition</code> when it runs.</li>
<li>A Discord message can be sent twice after a lost answer.</li>
</ul>
<h2 id="what-the-product-would-look-like-under-the-rejected-options">What the product would look like under the rejected options</h2>
<ul>
<li><strong>Linear list:</strong> no Else; two workflows for two outcomes.</li>
<li><strong>Generic graph:</strong> several conditions and joins; the validator must detect cycles and unreachable nodes, and the engine must walk edges.</li>
</ul>
</article>

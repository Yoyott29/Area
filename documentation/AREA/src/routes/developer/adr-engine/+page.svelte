<svelte:head>
  <title>Engine execution (ADR 03) - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1
  id="03---how-the-engine-detects-and-runs-events"
>03 - How the engine detects and runs events</h1>
<ul>
<li><strong>Status:</strong> Superseded by <a href="/developer/adr-engine-graph">04</a></li>
<li><strong>Superseded on:</strong> 2027-01-01</li>
<li><strong>Date:</strong> 2026-12-01</li>
<li><strong>Accepted on:</strong> 2026-12-10</li>
<li><strong>See also:</strong> <a
  href="/developer/architecture#7-hooks-and-engine-execution-model"
>area.md section 7</a>, ENG-RETRY, <a href="/developer/adr-workflow-storage">02</a></li>
</ul>
<h2 id="why-this-decision-matters">Why this decision matters</h2>
<p>This is the workflow engine decision (ENG-ADR requires one). It decides how events are detected with nobody logged in, why the same event never fires twice, and how retries avoid duplicate side effects.</p>
<h2 id="context">Context</h2>
<p>Hooks must run without any client open and must not treat the same occurrence as new indefinitely (subject). The demo runs on a laptop with Docker Compose, without a public URL. Third-party APIs fail transiently. ENG-RETRY requires bounded retries with growing delays, no broker, a dead letter store and replay.</p>
<h2 id="considered-options">Considered options</h2>
<ol>
<li><strong>Webhooks</strong> (the service calls us).</li>
<li><strong>Polling</strong> from an in-process <code>BackgroundService</code>, PostgreSQL as the work queue, dedup by a unique constraint.</li>
<li><strong>Polling with a job library</strong> (Hangfire or Quartz.NET) for scheduling and retries.</li>
<li><strong>A broker</strong> (RabbitMQ, Redis streams) between hooks and workers.</li>
</ol>
<h2 id="decision">Decision</h2>
<p>Option 2.</p>
<ul>
<li><code>HookScheduler</code> (BackgroundService) reads the areas that are <code>enabled</code> and whose <code>next_poll_at</code> has passed, then for each one opens a transaction, moves <code>next_poll_at</code> forward with a compare-and-set (the update lands only if the row is still enabled and still holds the value that was read), and inserts one <code>runs</code> row keyed on the tick it claimed. It never calls a third-party API: a slow or failing service cannot hold up the areas behind it, and a second replica that read the same row updates nothing. One tick, one run.</li>
<li>A connector that returns history seeds its cursor on the first poll and fires for nothing. An issue
opened, or a mail received, before the workflow asked to be told about new ones is not news to that
workflow: answering then replies to a request nobody made. <code>github.new_issue</code> and
<code>gmail.new_message</code> therefore store where the repository or the inbox stands and answer with no
event, and every item that arrives from then on fires once. The rule belongs to the connector rather than
to the loop, as decided here, and the timer trigger keeps firing on its first poll: it has no history to
suppress.</li>
<li><code>RunWorker</code> (BackgroundService) takes the oldest due run with <code>FOR UPDATE SKIP LOCKED</code>, so a second worker takes the next run instead of waiting behind it, calls <code>PollAsync</code> with the stored cursor under a timeout of its own, and records the result in one transaction: the trigger step, the <code>seen_events</code> row of the one event the run acts on (the first whose insert with <code>ON CONFLICT DO NOTHING</code> lands), the new cursor when the trigger left one and no unseen event remains, and the run's status. The other unseen events are not marked seen and the cursor stays where it was, so the trigger reports them again and a later run acts on each. A poll with nothing to act on deletes its run (a manual run stays), so the history only lists executions. A key an earlier run, another replica or a retry already inserted stays one row and is not acted on again, which is what keeps the same occurrence from firing twice. Retries: 4 attempts, 5 s / 15 s / 45 s with jitter, from configuration; a service that names a longer <code>Retry-After</code> wins. Exhausted and permanent failures go to <code>dead_letter</code>, and a worker that dies before deciding leaves its run queued and untouched, because the transaction never committed. Executing the reaction nodes is the next step, and the key the queue reports as acted on is where it takes over; a run whose reaction failed is then marked <code>failed</code>.</li>
<li>Webhooks may be added later for GitHub, feeding the same <code>seen_events</code> -> <code>runs</code> pipeline.</li>
</ul>
<h2 id="consequences">Consequences</h2>
<p><strong>Positive</strong></p>
<ul>
<li>Works on any machine, no public URL, no extra container.</li>
<li>Correctness comes from a database constraint, not from in-memory state: survives restarts, crashes and two concurrent instances.</li>
<li>Missed events are caught up by the next poll (cursor), unlike webhooks sent while we were down.</li>
<li>Two classes and plain SQL: understandable and testable by the whole team.</li>
</ul>
<p><strong>Negative (accepted)</strong></p>
<ul>
<li>Latency of up to one poll interval (30-60 s) instead of seconds.</li>
<li>API quota spent on polls; mitigated with ETag conditional requests (GitHub) and history ids (Gmail), and a minimum interval.</li>
<li><code>seen_events</code> grows with every event; needs a retention rule.</li>
<li>We write our own retry/backoff and claiming code instead of reusing Hangfire’s dashboard and retries.</li>
<li>Reactions whose outcome is unknown after a timeout and that cannot check for a previous effect (Discord) are not retried automatically: a human replays them.</li>
</ul>
<h2
  id="what-the-product-would-look-like-under-the-rejected-options"
>What the product would look like under the rejected options</h2>
<ul>
<li><strong>Webhooks only:</strong> the demo needs an ngrok-style tunnel; each service registration creates a webhook on GitHub; Gmail needs Google Pub/Sub; events during downtime are lost unless the provider retries.</li>
<li><strong>Hangfire/Quartz:</strong> an extra dependency and its tables; retries and a dashboard for free, but our dedup and per-step idempotency still have to be written, and the team learns one more framework.</li>
<li><strong>Broker:</strong> one more container to run, monitor and back up; required only for ENG-ASYNC, which we did not select.</li>
</ul>
</article>

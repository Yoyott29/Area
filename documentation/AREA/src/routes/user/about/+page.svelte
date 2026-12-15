<svelte:head>
  <title>About - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="about-area">About AREA</h1>
<p>AREA connects services through automations. An automation watches one service for an event (the <strong>trigger</strong>), optionally checks a <strong>condition</strong>, then runs one or more <strong>reactions</strong> in other services. The server runs automations on its own: nobody needs to be logged in, and no client needs to be open.</p>

<h2 id="example">An example: the MVP workflow</h2>
<ol>
<li><strong>When</strong> a new issue is opened on a public GitHub repository,</li>
<li><strong>Only if</strong> its title contains <code>urgent</code>,</li>
<li><strong>Then</strong> post a message on a Discord channel and send a push notification to a phone (ntfy).</li>
</ol>
<p>Step-by-step demo scripts: from the browser, <code>src/web-client/DEMO.md</code>; from the Android app, <code>src/mobile/DEMO.md</code>.</p>

<h2 id="features">What you can do</h2>
<table>
<thead>
<tr><th>Feature</th><th>Web client</th><th>Android app</th></tr>
</thead>
<tbody>
<tr><td>Create an account and log in (email and password)</td><td>Yes</td><td>Yes</td></tr>
<tr><td>Build an automation: trigger, optional condition, one or more reactions</td><td>Yes</td><td>No (the subject keeps building on the web)</td></tr>
<tr><td>List your automations with their trigger and state</td><td>Yes</td><td>Yes, with the last run</td></tr>
<tr><td>Switch an automation on or off</td><td>Yes</td><td>Yes</td></tr>
<tr><td>See the run history: status of each run and of each step, with the error message</td><td>Yes</td><td>Yes</td></tr>
<tr><td>Run an automation now (<em>Check now</em>)</td><td>No (the server checks every minute)</td><td>Yes</td></tr>
<tr><td>French and English interface</td><td>Yes (FR / EN in the header)</td><td>Yes (FR / EN buttons, phone language by default)</td></tr>
<tr><td>Connect a service with OAuth2 (Gmail)</td><td colspan="2">In progress: the server side exists, the clients do not offer it yet</td></tr>
</tbody>
</table>
<p>Sessions: on the web, the login is kept in the page only, so reloading it logs you out; on Android, it is stored securely and lasts 24 hours.</p>

<h2 id="catalogue">Services, triggers and reactions</h2>
<p>The live list, with every parameter and its description, is served by the API at <code>/about.json</code>. Parameters marked * are required. The outputs of the trigger can be inserted into the reactions with <code>&#123;&#123; trigger.key &#125;&#125;</code>, for example <code>&#123;&#123; trigger.title &#125;&#125;</code>.</p>
<table>
<thead>
<tr><th>Service</th><th>Kind</th><th>Node</th><th>Parameters</th><th>Outputs</th></tr>
</thead>
<tbody>
<tr><td>Timer</td><td>Trigger</td><td><code>timer.every_x_minutes</code>: fires every X minutes</td><td><code>minutes</code>* (1 to 1440)</td><td><code>fired_at</code></td></tr>
<tr><td>Timer</td><td>Trigger</td><td><code>timer.every_day_at</code>: fires once a day at a given time (UTC)</td><td><code>hour</code>* (0 to 23), <code>minute</code> (0 to 59)</td><td><code>fired_at</code></td></tr>
<tr><td>GitHub</td><td>Trigger</td><td><code>github.new_issue</code>: a new issue is opened on a repository</td><td><code>owner</code>*, <code>repo</code>*</td><td><code>number</code>, <code>title</code>, <code>url</code>, <code>author</code>, <code>labels</code></td></tr>
<tr><td>GitHub</td><td>Trigger</td><td><code>github.new_pull_request</code>: a new pull request is opened on a repository</td><td><code>owner</code>*, <code>repo</code>*</td><td><code>number</code>, <code>title</code>, <code>url</code>, <code>author</code>, <code>head_branch</code>, <code>base_branch</code>, <code>draft</code></td></tr>
<tr><td>GitHub</td><td>Reaction</td><td><code>github.comment_issue</code>: comments on an issue</td><td><code>owner</code>*, <code>repo</code>*, <code>issue_number</code>*, <code>body</code>*</td><td><code>url</code></td></tr>
<tr><td>Discord</td><td>Reaction</td><td><code>discord.send_webhook_message</code>: posts a message in a channel</td><td><code>content</code>*, <code>webhook_url</code></td><td><code>content</code></td></tr>
<tr><td>Discord</td><td>Reaction</td><td><code>discord.send_embed_message</code>: posts a rich card (title, text, link, colour) in a channel</td><td><code>title</code>*, <code>description</code>, <code>url</code>, <code>color</code> (0 to 16777215), <code>webhook_url</code></td><td><code>title</code></td></tr>
<tr><td>ntfy</td><td>Reaction</td><td><code>ntfy.send_notification</code>: sends a push notification to the phones subscribed to a topic</td><td><code>topic</code>*, <code>message</code>*, <code>title</code></td><td><code>message_id</code></td></tr>
<tr><td>ntfy</td><td>Reaction</td><td><code>ntfy.send_priority_notification</code>: sends a push notification with a chosen priority and a link opened on tap</td><td><code>topic</code>*, <code>message</code>*, <code>priority</code>* (1 to 5), <code>title</code>, <code>click</code></td><td><code>message_id</code>, <code>priority</code></td></tr>
<tr><td>Gmail</td><td>Trigger</td><td><code>gmail.new_message</code>: a new email arrives</td><td><code>query</code>, <code>max_results</code></td><td><code>message_id</code>, <code>thread_id</code>, <code>from</code>, <code>to</code>, <code>subject</code>, <code>snippet</code>, <code>received_at</code>, <code>label_ids</code></td></tr>
<tr><td>Gmail</td><td>Reaction</td><td><code>gmail.send_email</code>: sends an email</td><td><code>to</code>*, <code>subject</code>*, <code>body</code>*, <code>cc</code>, <code>html</code></td><td><code>message_id</code>, <code>thread_id</code></td></tr>
</tbody>
</table>
<ul>
<li><strong>GitHub</strong> uses your own account once you connect it on the <em>Services</em> page (when the server has a GitHub OAuth App configured). Until then it reads public repositories with the server's token (<code>GITHUB_TOKEN</code> in <code>.env</code>), which needs the <em>Issues: Read and write</em> permission on the repository to comment on issues. The <em>Services</em> page says which of the two your automations use.</li>
<li><strong>Discord</strong> needs the webhook URL of the channel: channel settings, <em>Integrations</em>, <em>Webhooks</em>, <em>New Webhook</em>, <em>Copy Webhook URL</em>.</li>
<li><strong>ntfy</strong> needs no account: install the ntfy app, subscribe to a topic name nobody can guess, and use the same name in the reaction.</li>
<li><strong>Gmail</strong> needs a Google account connected through OAuth2, which is still in progress.</li>
</ul>

<h2 id="conditions">Conditions</h2>
<p>A condition compares one output of the trigger with a value. The reactions of the <em>Then</em> branch run when it is true, those of the <em>Otherwise</em> branch when it is false. Text comparisons ignore case: <code>Urgent</code> and <code>urgent</code> match.</p>
<table>
<thead>
<tr><th>Operator</th><th>True when the output…</th></tr>
</thead>
<tbody>
<tr><td><code>equals</code> / <code>not_equals</code></td><td>is (or is not) exactly the value</td></tr>
<tr><td><code>contains</code> / <code>not_contains</code></td><td>contains (or does not contain) the value; on a list such as <code>labels</code>, has (or has not) that item</td></tr>
<tr><td><code>starts_with</code> / <code>ends_with</code></td><td>starts or ends with the value</td></tr>
<tr><td><code>greater_than</code> / <code>less_than</code></td><td>is a number greater or smaller than the value</td></tr>
<tr><td><code>is_empty</code> / <code>is_not_empty</code></td><td>is empty (or not); these take no value</td></tr>
</tbody>
</table>

<h2 id="runs">What happens when an automation runs</h2>
<ul>
<li>The server checks each enabled trigger about once a minute. The first check only records what already exists, so old issues or emails never fire.</li>
<li>Each event is handled once: it has a unique key in the database, even after a restart.</li>
<li>Every run is recorded with the status of each step: trigger, condition, each reaction. A failed step shows its error message.</li>
<li>A temporary failure of the trigger (network, rate limit) is retried with growing delays before the run is marked failed. A switched-off automation is not checked.</li>
</ul>

<h2 id="more">Learn more</h2>
<ul>
<li><a href="/user/getting-started">Getting started</a>: create your first automation on the web and follow it on Android.</li>
<li><a href="/developer/architecture">System architecture</a>: how the API, the engine and the connectors work.</li>
</ul>
</article>

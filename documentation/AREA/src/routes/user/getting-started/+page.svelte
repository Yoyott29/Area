<svelte:head>
  <title>Getting started - AREA docs</title>
</svelte:head>

<h1 class="text-3xl font-semibold">Getting started</h1>
<p class="mt-1 mb-8 text-[15px] text-[#7f9189]">Create your first automation</p>

<p class="max-w-[100ch] leading-7">
  AREA runs reactions in other services when something happens in one of them, even when you are
  not logged in. These steps assume the stack is running: see the
  <a
    href="https://github.com/Yoyott29/Area#run-area-on-a-clean-machine"
    class="text-accent hover:underline">README</a
  > to start it with Docker Compose.
</p>

<h2 class="mt-8 text-xl font-semibold">On the web client</h2>
<ol class="mt-3 max-w-[100ch] list-decimal space-y-3 pl-6 leading-7">
  <li>
    <strong>Create an account.</strong> Open <code>http://localhost:8081</code>, choose
    <em>Create account</em>, then sign in. The <strong>FR</strong> / <strong>EN</strong> buttons of
    the header switch the language. The session lives in the page: reloading it signs you out, and
    <em>Sign out</em> in the header ends it.
  </li>
  <li>
    <strong>Choose a trigger.</strong> In <em>Build an automation</em>, name the automation and
    pick the event that starts it, for example <em>GitHub: new issue</em> with the owner and the name
    of a public repository.
  </li>
  <li>
    <strong>Add a condition (optional).</strong> Continue only when a value of the event matches,
    for example the issue title contains <code>urgent</code>.
  </li>
  <li>
    <strong>Add reactions.</strong> For example a Discord message (paste the webhook URL of your
    channel) and an ntfy notification (the topic your phone is subscribed to). Messages can include
    values of the event, such as the issue title.
  </li>
  <li>
    <strong>Follow its runs.</strong> In <em>My automations</em>, pause or resume each automation
    and open its recent runs to see which steps succeeded or failed, and why. The server checks
    the trigger about once a minute; its first check only records what already exists, so wait a
    minute after creating the automation before opening a new issue.
  </li>
</ol>

<p class="mt-3 max-w-[100ch] leading-7">
  A complete walkthrough with the MVP workflow is in <code>src/web-client/DEMO.md</code>.
</p>

<h2 class="mt-8 text-xl font-semibold">On the Android app</h2>
<ol class="mt-3 max-w-[100ch] list-decimal space-y-3 pl-6 leading-7">
  <li>
    <strong>Install it.</strong> On a phone on the same network as the server, open
    <code>http://&lt;server-ip&gt;:8082/client.apk</code> and install the app.
  </li>
  <li>
    <strong>Connect to the server.</strong> Enter <code>http://&lt;server-ip&gt;:8080</code>, then
    log in with the same account as on the web. The session lasts 24 hours.
  </li>
  <li>
    <strong>Manage your automations.</strong> See the list, switch an automation on or off, tap
    <em>Check now</em> to run it at once, and open its executions to see each step. Automations are
    created on the web client.
  </li>
  <li>
    <strong>Choose the language.</strong> The <strong>FR</strong> and <strong>EN</strong> buttons
    switch the app between French and English; by default it follows the language of the phone.
  </li>
</ol>

<h2 class="mt-8 text-xl font-semibold">Where to get what you need</h2>
<ul class="mt-3 max-w-[100ch] list-disc space-y-3 pl-6 leading-7">
  <li>
    <strong>Discord webhook:</strong> channel settings, <em>Integrations</em>,
    <em>Webhooks</em>, <em>New Webhook</em>, then <em>Copy Webhook URL</em>.
  </li>
  <li>
    <strong>ntfy topic:</strong> install the ntfy app (<a
      href="https://ntfy.sh"
      class="text-accent hover:underline">ntfy.sh</a
    >), subscribe to a topic name nobody can guess, and use the same name in the reaction.
  </li>
  <li>
    <strong>The list of services, triggers and reactions</strong> with their parameters:
    <code>http://localhost:8080/about.json</code>.
  </li>
</ul>

<p class="mt-8 max-w-[100ch] leading-7">
  For how the workflow model and the engine work, see the
  <a href="/developer/architecture" class="text-accent hover:underline">architecture</a>
  and the <a href="/developer/roadmap" class="text-accent hover:underline">roadmap</a>.
</p>

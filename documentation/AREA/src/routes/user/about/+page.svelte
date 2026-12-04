<svelte:head>
  <title>About - AREA docs</title>
</svelte:head>

<h1 class="text-3xl font-semibold">About AREA</h1>
<p class="mt-1 mb-8 text-[15px] text-[#7f9189]">A service automation platform under development</p>

<p class="max-w-[100ch] leading-7">
  AREA connects services through user-defined automations. Choose an event in one service,
  optionally add a condition, then run one or more actions in another service.
</p>

<h2 class="mt-9 text-lg font-semibold">A workflow example</h2>
<ol class="mt-3 max-w-[100ch] list-decimal space-y-1.5 pl-6 leading-7">
  <li><strong>When:</strong> a new issue is opened on GitHub.</li>
  <li><strong>Only if:</strong> the issue has the <code>bug</code> label.</li>
  <li><strong>Then:</strong> send a Discord notification and an email; otherwise, send a simpler notification.</li>
</ol>

<h2 class="mt-9 text-lg font-semibold">Project status</h2>
<p class="mt-3 max-w-[100ch] leading-7">
  AREA is under development, the architecture and technical pages describe the current design
  and proposals; they are not a claim that every planned feature is already available.
</p>

<p class="mt-3 max-w-[100ch] leading-7">
  <a href="/developer/architecture" class="text-accent hover:underline">
    Read how an AREA workflow is designed →
  </a>
</p>

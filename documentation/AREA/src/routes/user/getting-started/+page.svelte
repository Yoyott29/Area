<svelte:head>
  <title>Getting started - AREA docs</title>
</svelte:head>

<h1 class="text-3xl font-semibold">Getting started</h1>
<p class="mt-1 mb-8 text-[15px] text-[#7f9189]">The planned workflow experience</p>

<p class="max-w-[100ch] leading-7">
  AREA is being built as a web and mobile automation platform. The product flow below describes
  the planned experience; availability depends on the current project milestone.
</p>

<ol class="mt-5 max-w-[100ch] list-decimal space-y-3 pl-6 leading-7">
  <li>
    <strong>Connect a service.</strong> Authorize AREA to access a service such as GitHub, or
    configure a supported webhook.
  </li>
  <li>
    <strong>Choose a trigger.</strong> Select an event, such as a newly opened issue, and fill in
    its required settings.
  </li>
  <li>
    <strong>Add conditions and reactions.</strong> Decide when the workflow should continue and
    what AREA should do next.
  </li>
  <li>
    <strong>Review its runs.</strong> Check the execution history to see which steps succeeded or
    need attention.
  </li>
</ol>

<p class="mt-5 max-w-[100ch] leading-7">
  For the exact workflow model and current implementation plan, see the
  <a href="/developer/architecture" class="text-accent hover:underline">architecture</a>
  and <a href="/developer/roadmap" class="text-accent hover:underline">roadmap</a>.
</p>

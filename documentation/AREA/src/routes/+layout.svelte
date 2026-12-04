<script>
  import { afterNavigate } from '$app/navigation';
  import Sidebar from '$lib/components/Sidebar.svelte';
  import './layout.css';

  let { children } = $props();
  let main = $state();

  afterNavigate(() => {
    main?.scrollTo(0, 0);
  });
</script>

<svelte:head>
  <meta
    name="description"
    content="User and developer documentation for AREA, a service automation platform."
  />
</svelte:head>

<a
  href="#content"
  class="sr-only z-50 rounded bg-accent px-3 py-2 text-[#0d1210] focus:not-sr-only focus:fixed focus:top-2 focus:left-2"
>
  Skip to content
</a>

<div class="flex h-screen flex-col bg-[#0d1210] text-[#d8e4de] md:flex-row">
  <Sidebar />
  <main
    id="content"
    tabindex="-1"
    bind:this={main}
    class="min-h-0 min-w-0 flex-1 overflow-y-auto"
  >
    <div class="mx-auto w-full max-w-5xl px-6 pt-8 pb-16 sm:px-8 sm:pt-12 sm:pb-24 lg:px-16">
      {@render children()}
    </div>
  </main>
</div>

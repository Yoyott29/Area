<script>
  import { page as current } from '$app/state';
  import {
    developerPages,
    developerSections,
    userPages,
    userSections
  } from '$lib/pages.js';

  function modeFor(path) {
    return path.startsWith('/developer/') ? 'Developer' : 'User';
  }

  let mode = $derived(modeFor(current.url.pathname));
  let pages = $derived(mode === 'User' ? userPages : developerPages);
  let sections = $derived(mode === 'User' ? userSections : developerSections);
</script>

<nav
  aria-label="AREA documentation"
  class="flex max-h-[45vh] w-full shrink-0 flex-col overflow-y-auto border-b border-[#1e2b26] bg-[#0a0e0c] py-5 md:h-screen md:max-h-none md:w-72 md:border-r md:border-b-0 md:py-7"
>
  <a href="/" class="mb-5 flex items-center gap-3 border-b border-[#1e2b26] px-6 pb-5">
    <span class="grid size-9 place-items-center rounded-md border border-accent/50 bg-accent/10 font-mono font-bold text-accent">
      A
    </span>
    <span>
      <span class="block font-mono text-lg font-bold tracking-widest text-[#d8e4de]">AREA</span>
      <span class="block font-mono text-[10px] tracking-[0.2em] text-[#7f9189] uppercase">Documentation</span>
    </span>
  </a>

  <div
    class="mx-6 grid grid-cols-2 rounded-md border border-[#1e2b26] bg-[#0d1210] p-0.5 font-mono text-xs"
    role="group"
    aria-label="Documentation part"
  >
    <a
      href="/user/about"
      aria-current={mode === 'User' ? 'page' : undefined}
      class="rounded py-1.5 text-center transition-colors {mode === 'User'
        ? 'bg-accent/15 text-accent'
        : 'text-[#7f9189] hover:text-[#d8e4de]'}"
    >
      User
    </a>
    <a
      href="/developer/architecture"
      aria-current={mode === 'Developer' ? 'page' : undefined}
      class="rounded py-1.5 text-center transition-colors {mode === 'Developer'
        ? 'bg-accent/15 text-accent'
        : 'text-[#7f9189] hover:text-[#d8e4de]'}"
    >
      Developer
    </a>
  </div>

  {#each sections as section, n (section.title)}
    {@const sectionPages = pages.filter((document) => document.section === n)}

    <div class="flex flex-col">
      <h2 class="mt-5 px-6 py-1 font-mono text-base font-bold text-[#d8e4de]">
        {section.title}
      </h2>
      <ul>
        {#each sectionPages as document (document.path)}
          {@const active = current.url.pathname === document.path}
          <li>
            <a
              href={document.path}
              aria-current={active ? 'page' : undefined}
              class="flex w-full items-center border-l-2 px-6 py-[7px] text-sm transition-colors {active
                ? 'border-accent bg-accent/[0.06] text-accent'
                : 'border-transparent text-[#7f9189] hover:text-[#d8e4de]'}"
            >
              {document.title}
            </a>
          </li>
        {/each}
      </ul>
    </div>
  {/each}
</nav>

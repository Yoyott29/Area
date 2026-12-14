<script>
  const starPattern =
    'radial-gradient(1px 1px at 20px 30px, #d8e4de, transparent), radial-gradient(1px 1px at 90px 120px, #d8e4de, transparent), radial-gradient(1.5px 1.5px at 160px 60px, var(--accent), transparent), radial-gradient(1px 1px at 40px 160px, #7f9189, transparent), radial-gradient(1px 1px at 130px 180px, #d8e4de, transparent)';

  const cards = [
    {
      title: 'User',
      text: 'Learn what AREA does, its services and how to create your first automation.',
      href: '/user/about',
      cta: 'Read the user guide'
    },
    {
      title: 'Developer',
      text: 'Explore the architecture, stack decisions, roadmap and implementation notes.',
      href: '/developer/architecture',
      cta: 'Read the developer docs'
    }
  ];
</script>

<svelte:head>
  <title>AREA Documentation</title>
</svelte:head>

<section class="relative isolate overflow-hidden rounded-xl border border-[#1e2b26] bg-[#0a0e0c] px-6 pt-20 pb-24 text-center sm:pt-28 sm:pb-32">
  <div
    class="absolute inset-0 -z-10 opacity-60 motion-safe:animate-drift"
    style:background-image={starPattern}
    aria-hidden="true"
  ></div>
  <div
    class="absolute inset-0 -z-10 bg-[radial-gradient(ellipse_65%_45%_at_50%_35%,rgb(63_190_214/0.12),transparent_70%),radial-gradient(ellipse_70%_35%_at_50%_110%,color-mix(in_oklab,var(--accent)_18%,transparent),transparent_70%)]"
    aria-hidden="true"
  ></div>
  <div
    class="pointer-events-none absolute inset-0 -z-10 bg-[repeating-linear-gradient(to_bottom,transparent_0,transparent_2px,rgb(0_0_0/0.18)_3px)]"
    aria-hidden="true"
  ></div>

  <div class="relative flex flex-col items-center">
    <p class="mb-6 font-mono text-xs tracking-[0.4em] text-accent uppercase">Epitech project</p>
    <h1 class="font-mono text-5xl font-bold tracking-[0.2em] text-[#d8e4de] sm:text-6xl">AREA</h1>
    <div class="mt-8 flex w-full max-w-3xl items-center gap-4">
      <span class="h-px flex-1 bg-gradient-to-r from-transparent to-accent/60"></span>
      <h2 class="text-center font-mono text-lg font-semibold tracking-[0.2em] text-[#d8e4de] sm:text-2xl sm:tracking-[0.4em]">
        DOCUMENTATION
      </h2>
      <span class="h-px flex-1 bg-gradient-to-l from-transparent to-accent/60"></span>
    </div>
    <p class="mt-6 max-w-[58ch] leading-7 text-[#7f9189]">
      Automate work across services: choose a trigger, add optional conditions, and connect the
      actions you want to run.
    </p>
  </div>
</section>

<div class="mt-8 grid gap-4 sm:grid-cols-2">
  {#each cards as card (card.title)}
    <a
      href={card.href}
      class="block rounded-xl border border-[#1e2b26] bg-[#0a0e0c] p-6 transition-colors hover:border-accent/60"
    >
      <h2 class="font-mono text-lg font-semibold text-[#d8e4de]">{card.title}</h2>
      <p class="mt-2 leading-7 text-[#7f9189]">{card.text}</p>
      <span class="mt-4 inline-block font-mono text-sm text-accent">{card.cta} →</span>
    </a>
  {/each}
</div>

<script>
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import WorkflowBuilder from '#lib/components/WorkflowBuilder.svelte';
</script>

<svelte:head>
	<title>{m.builder_title()} — AREA</title>
</svelte:head>

<AppHeader />
<main>
	<WorkflowBuilder />
</main>

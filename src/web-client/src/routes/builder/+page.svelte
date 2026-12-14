<script>
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import WorkflowBuilder from '#lib/components/WorkflowBuilder.svelte';

	let workflowId = $derived(page.url.searchParams.get('edit'));
</script>

<svelte:head>
	<title>{workflowId ? m.builder_edit_title() : m.builder_title()} — AREA</title>
</svelte:head>

<AppHeader />
<main>
	<WorkflowBuilder {workflowId} />
</main>

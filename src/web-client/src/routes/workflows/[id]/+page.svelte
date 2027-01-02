<script>
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import { getAccessToken } from '#lib/api/auth.js';
	import { getWorkflow } from '#lib/api/workflows.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import WorkflowSettings from '#lib/workflow/WorkflowSettings.svelte';

	let area = $state(null);
	let loadError = $state('');

	$effect(() => {
		const id = page.params.id;
		const controller = new AbortController();
		area = null;
		loadError = '';

		if (!getAccessToken()) {
			loadError = m.automations_auth_required();
			return;
		}

		getWorkflow(id, controller.signal).then(
			(loaded) => {
				if (!controller.signal.aborted) area = loaded;
			},
			(error) => {
				if (controller.signal.aborted) return;
				console.error(`Unable to load automation ${id}`, error);
				loadError = getErrorMessage(error);
			}
		);

		return () => controller.abort();
	});

	function getErrorMessage(error) {
		if (error.kind === 'configuration') return m.automations_api_configuration_error();
		if (error.kind === 'network') return m.automations_network_error();
		if (error.kind === 'invalid_response') return m.automations_invalid_response();
		if (error.status === 401) return m.automations_auth_required();
		if (error.status === 404) return m.automations_not_found();
		if (error.kind === 'http') return m.automations_server_error({ status: error.status });
		return m.automations_unexpected_error();
	}
</script>

<svelte:head>
	<title>{area?.name ?? m.wf_settings_title()} — AREA</title>
</svelte:head>

<AppHeader />

<main>
	<a href="/automations">{m.automations_link()}</a>

	{#if area}
		<h1>{area.name}</h1>
		{#key area.id}
			<WorkflowSettings {area} />
		{/key}
	{:else if loadError}
		<p role="alert">{loadError}</p>
	{:else}
		<p role="status" aria-live="polite">{m.wf_settings_loading()}</p>
	{/if}
</main>

<style>
	main {
		width: min(100% - 2rem, 48rem);
		margin-inline: auto;
		padding-block: clamp(2.5rem, 8vw, 5rem);
		color: #d8e4de;
	}

	a {
		color: #ffb17e;
		font-weight: 700;
	}

	h1 {
		color: #f3f7f5;
		font-family: var(--font-display);
		overflow-wrap: anywhere;
	}
</style>

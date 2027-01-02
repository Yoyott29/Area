<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { getAccessToken } from '#lib/api/auth.js';
	import { listRuns } from '#lib/api/runs.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import { getErrorMessage } from '#lib/runs/error-message.js';
	import { appendRuns, readRuns, startPaging } from '#lib/runs/helpers.js';
	import RunPanel from '#lib/runs/RunPanel.svelte';
	import RunRow from '#lib/runs/RunRow.svelte';

	const PAGE_SIZE = 20;
	const filters = [
		{ value: 'all', label: m.logs_filter_all },
		{ value: 'succeeded', label: m.logs_filter_succeeded },
		{ value: 'failed', label: m.logs_filter_failed },
		{ value: 'running', label: m.logs_filter_running }
	];

	let listState = $state('loading');
	let listError = $state('');
	let filter = $state('all');
	let runs = $state.raw([]);
	let hasMore = $state(false);
	let moreBusy = $state(false);
	let moreError = $state('');
	let selected = $state.raw(null);

	let paging;
	let controller;

	onMount(() => {
		loadRuns();
		return () => controller?.abort();
	});

	async function readNext(signal) {
		const page = await readRuns(
			paging,
			(query) => listRuns({ ...query, signal }),
			PAGE_SIZE
		);
		if (signal.aborted) return;
		paging = page.paging;
		hasMore = page.hasMore;
		runs = appendRuns(runs, page.items);
	}

	async function loadRuns() {
		controller?.abort();
		selected = null;
		moreBusy = false;
		moreError = '';
		listError = '';
		if (!getAccessToken()) {
			listState = 'auth_required';
			return;
		}

		const { signal } = (controller = new AbortController());
		listState = 'loading';
		runs = [];
		paging = startPaging(filter);

		try {
			await readNext(signal);
			if (signal.aborted) return;
			listState = runs.length ? 'ready' : 'empty';
		} catch (error) {
			if (signal.aborted) return;
			console.error('Unable to load the runs', error);
			listError = getErrorMessage(error);
			listState = error.status === 401 ? 'auth_required' : 'failed';
		}
	}

	async function loadMore() {
		if (moreBusy) return;
		const { signal } = controller;
		moreBusy = true;
		moreError = '';

		try {
			await readNext(signal);
		} catch (error) {
			if (signal.aborted) return;
			console.error('Unable to load more runs', error);
			moreError = getErrorMessage(error);
		} finally {
			if (!signal.aborted) moreBusy = false;
		}
	}

	function chooseFilter(value) {
		if (value === filter) return;
		filter = value;
		loadRuns();
	}

	function closePanel() {
		const { id } = selected;
		selected = null;
		document.getElementById(`run-${id}`)?.focus();
	}
</script>

<svelte:head>
	<title>{m.logs_title()} — AREA</title>
</svelte:head>

<AppHeader />

<main>
	<header class="page-heading">
		<p class="eyebrow">{m.logs_eyebrow()}</p>
		<h1>{m.logs_title()}</h1>
		<p class="intro">{m.logs_description()}</p>
	</header>

	{#if listState === 'auth_required'}
		<p class="auth-notice" role="note">
			{m.logs_auth_required()}
			<a href="/login">{m.automations_sign_in()}</a>
		</p>
	{:else}
		<div class="toolbar">
			<div class="filters" role="group" aria-label={m.logs_filter_label()}>
				{#each filters as option (option.value)}
					<button
						class="secondary-button"
						type="button"
						aria-pressed={filter === option.value}
						onclick={() => chooseFilter(option.value)}
					>
						{option.label()}
					</button>
				{/each}
			</div>
			<button
				class="secondary-button"
				type="button"
				disabled={listState === 'loading'}
				onclick={loadRuns}
			>
				{m.automations_refresh()}
			</button>
		</div>

		{#if listState === 'loading'}
			<p role="status" aria-live="polite">{m.logs_loading()}</p>
		{:else if listState === 'failed'}
			<p class="error" role="alert">{listError}</p>
			<button class="secondary-button" type="button" onclick={loadRuns}>
				{m.automations_retry()}
			</button>
		{:else if listState === 'empty'}
			<p role="status">{filter === 'all' ? m.logs_empty() : m.logs_empty_filter()}</p>
		{:else}
			<div class="content" class:with-panel={selected}>
				<div class="list">
					<div class="table-wrap">
						<table aria-label={m.logs_title()}>
							<thead>
								<tr>
									<th scope="col">{m.logs_column_time()}</th>
									<th scope="col">{m.logs_column_automation()}</th>
									<th scope="col">{m.logs_column_status()}</th>
									<th scope="col">{m.logs_column_branch()}</th>
									<th scope="col">{m.logs_column_duration()}</th>
									<th scope="col">{m.logs_column_error()}</th>
								</tr>
							</thead>
							<tbody>
								{#each runs as run (run.id)}
									<RunRow
										{run}
										selected={selected?.id === run.id}
										onopen={() => (selected = run)}
									/>
								{/each}
							</tbody>
						</table>
					</div>
					{#if moreError}
						<p class="error" role="alert">{moreError}</p>
					{/if}
					{#if hasMore}
						<button
							class="secondary-button"
							type="button"
							disabled={moreBusy}
							aria-busy={moreBusy}
							onclick={loadMore}
						>
							{moreBusy ? m.logs_loading() : m.logs_load_more()}
						</button>
					{/if}
				</div>
				{#if selected}
					{#key selected.id}
						<RunPanel run={selected} onclose={closePanel} />
					{/key}
				{/if}
			</div>
		{/if}
	{/if}
</main>

<style>
	main {
		width: min(100% - 2rem, 72rem);
		margin-inline: auto;
		padding-block: clamp(2.5rem, 8vw, 5rem);
	}

	.page-heading {
		max-width: 48rem;
		margin-bottom: 2rem;
	}

	.eyebrow {
		margin: 0 0 0.75rem;
		color: #ff8a3d;
		font-family: var(--font-display);
		font-size: 0.8rem;
		letter-spacing: 0.16em;
		text-transform: uppercase;
	}

	h1 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: clamp(2rem, 6vw, 3.5rem);
		line-height: 1.3;
	}

	.intro {
		max-width: 60ch;
		margin: 1rem 0 0;
		color: #aab9b1;
		line-height: 1.7;
	}

	.auth-notice {
		margin: 0 0 1rem;
		padding: 0.9rem 1rem;
		border-left: 3px solid #ffb17e;
		background: #18211d;
		color: #d8e4de;
		line-height: 1.6;
	}

	.auth-notice a {
		margin-left: 0.4rem;
		color: #ffb17e;
		font-weight: 700;
	}

	.toolbar,
	.filters {
		display: flex;
		flex-wrap: wrap;
		gap: 0.75rem;
	}

	.toolbar {
		justify-content: space-between;
		margin-bottom: 1rem;
	}

	.content {
		display: grid;
		align-items: start;
		gap: 1rem;
	}

	.list {
		display: grid;
		justify-items: start;
		gap: 1rem;
		min-width: 0;
	}

	.table-wrap {
		width: 100%;
		overflow-x: auto;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	table {
		width: 100%;
		border-collapse: collapse;
		font-size: 0.9rem;
	}

	th {
		padding: 0.75rem;
		color: #aab9b1;
		text-align: left;
		white-space: nowrap;
	}

	.secondary-button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.secondary-button[aria-pressed='true'] {
		border-color: #ff8a3d;
		background: #ff8a3d;
		color: #0d1210;
	}

	button:disabled {
		cursor: not-allowed;
		opacity: 0.6;
	}

	button:focus-visible,
	a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.error {
		margin: 0 0 1rem;
		color: #ff9a8b;
		line-height: 1.5;
		overflow-wrap: anywhere;
	}

	@media (min-width: 64rem) {
		.content.with-panel {
			grid-template-columns: minmax(0, 1fr) 24rem;
		}
	}
</style>

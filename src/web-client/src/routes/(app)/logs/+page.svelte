<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { href } from '#lib/nav.js';
	import { listRuns } from '#lib/api/runs.js';
	import { isAbortError } from '#lib/api/client.js';
	import { formatDateTime, formatDuration, formatRelative } from '#lib/format.js';
	import RunTimeline from '#lib/runs/RunTimeline.svelte';
	import { durationMs, failedStep, isActiveRun, isFailedRun } from '#lib/runs/helpers.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import {
		Button,
		Drawer,
		EmptyState,
		ErrorState,
		Icon,
		IconButton,
		PageMeta,
		SearchInput,
		Segmented,
		Skeleton,
		StatusPill,
		Switch
	} from '#lib/ui';

	let runs = $state.raw([]);
	let status = $state('loading');
	let error = $state.raw(null);
	let filter = $state('all');
	let query = $state('');
	let auto = $state(true);
	let refreshing = $state(false);
	let selectedId = $state(null);
	let drawerOpen = $state(false);
	let updatedAt = $state(null);

	let controller;
	async function load({ silent = false } = {}) {
		controller?.abort();
		controller = new AbortController();
		if (!silent) status = 'loading';
		else refreshing = true;
		try {
			runs = await listRuns({ limit: 100, signal: controller.signal });
			updatedAt = Date.now();
			status = 'ready';
		} catch (err) {
			if (isAbortError(err)) return;
			if (!silent || status !== 'ready') {
				error = err;
				status = 'error';
			}
		} finally {
			refreshing = false;
		}
	}

	onMount(() => {
		catalog.load();
		load();
		return () => controller?.abort();
	});

	$effect(() => {
		if (!auto || status !== 'ready') return;
		const timer = setInterval(() => load({ silent: true }), 5000);
		return () => clearInterval(timer);
	});

	const DAY = 24 * 3600 * 1000;
	const failures24h = $derived(runs.filter((r) => isFailedRun(r) && Date.now() - Date.parse(r.createdAt) < DAY).length);

	const filtered = $derived.by(() => {
		const q = query.trim().toLowerCase();
		return runs.filter((r) => {
			if (filter === 'failed' && !isFailedRun(r)) return false;
			if (filter === 'succeeded' && r.status !== 'succeeded') return false;
			if (filter === 'running' && !isActiveRun(r)) return false;
			return !q || (r.areaName ?? '').toLowerCase().includes(q);
		});
	});

	const options = $derived([
		{ value: 'all', label: m.logs_filter_all() },
		{ value: 'failed', label: m.logs_filter_failed() },
		{ value: 'succeeded', label: m.logs_filter_succeeded() },
		{ value: 'running', label: m.logs_filter_running() }
	]);

	const selected = $derived(runs.find((r) => r.id === selectedId) ?? null);

	function open(run) {
		selectedId = run.id;
		drawerOpen = true;
	}

	function errorSummary(run) {
		const step = failedStep(run);
		if (!run.errorCode && !step) return '';
		return [step?.nodeId, run.errorCode ?? step?.errorCode].filter(Boolean).join(' · ');
	}
</script>

<PageMeta title={m.logs_title()}>
	{#snippet actions()}
		<IconButton icon="refresh" label={m.logs_refresh()} size="sm" loading={refreshing} onclick={() => load({ silent: true })} />
	{/snippet}
</PageMeta>

<div class="page">
	{#if status === 'loading'}
		<div class="stack" aria-busy="true">
			<Skeleton height="34px" width="320px" />
			{#each [0, 1, 2, 3, 4] as n (n)}<Skeleton height="40px" />{/each}
		</div>
	{:else if status === 'error'}
		<ErrorState {error} onretry={() => load()} />
	{:else if runs.length === 0}
		<EmptyState icon="logs" title={m.logs_empty_title()} description={m.logs_empty_text()}>
			{#snippet action()}<Button variant="secondary" icon="workflow" href={href('/workflows')}>{m.logs_empty_cta()}</Button>{/snippet}
		</EmptyState>
	{:else}
		{#if failures24h > 0}
			<div class="alert" role="alert">
				<Icon name="alert-triangle" size={16} />
				<p>{failures24h === 1 ? m.logs_alert_one() : m.logs_alert_title({ count: failures24h })}</p>
				{#if filter !== 'failed'}<Button variant="danger-ghost" size="sm" onclick={() => (filter = 'failed')}>{m.logs_alert_action()}</Button>{/if}
			</div>
		{/if}

		<div class="toolbar">
			<div class="search"><SearchInput bind:value={query} label={m.logs_search_label()} placeholder={m.logs_search_placeholder()} shortcut="/" /></div>
			<Segmented bind:value={filter} {options} label={m.logs_filter_label()} />
			<span class="spacer"></span>
			<Switch size="sm" bind:checked={auto} label={m.logs_auto_refresh()} />
		</div>

		{#if filtered.length === 0}
			<EmptyState icon="search" title={m.logs_empty_filtered_title()} description={m.logs_empty_filtered_text()} />
		{:else}
			<div class="table-wrap">
				<table>
					<caption class="sr-only">{m.logs_table_label()}</caption>
					<thead>
						<tr>
							<th scope="col">{m.logs_col_time()}</th>
							<th scope="col">{m.logs_col_workflow()}</th>
							<th scope="col">{m.logs_col_status()}</th>
							<th scope="col" class="hide-sm">{m.logs_col_branch()}</th>
							<th scope="col" class="hide-sm">{m.logs_col_error()}</th>
							<th scope="col" class="num">{m.logs_col_duration()}</th>
						</tr>
					</thead>
					<tbody>
						{#each filtered as run (run.id)}
							<tr class:failed={isFailedRun(run)} class:sel={run.id === selectedId && drawerOpen} onclick={() => open(run)}>
								<td class="time">
									<button type="button" class="open" onclick={(e) => { e.stopPropagation(); open(run); }}>
										<span class="mono" title={formatDateTime(run.createdAt, { timeStyle: 'medium' })}>{formatRelative(run.createdAt)}</span>
									</button>
								</td>
								<td class="wf"><a class="truncate" href={href('/workflows/' + run.areaId)} onclick={(e) => e.stopPropagation()}>{run.areaName}</a></td>
								<td class="status"><StatusPill status={run.status} size="sm" /></td>
								<td class="hide-sm">
									{#if run.branch}<span class="mono subtle br">{run.branch === 'then' ? m.common_branch_then() : run.branch === 'else' ? m.common_branch_else() : run.branch}</span>{:else}<span class="subtle">—</span>{/if}
								</td>
								<td class="hide-sm err mono" class:has={errorSummary(run)}>{errorSummary(run) || ''}</td>
								<td class="num tabular subtle mono">{durationMs(run) != null ? formatDuration(durationMs(run)) : '—'}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
			<p class="foot subtle" aria-live="polite">
				{m.logs_count({ count: filtered.length })}{#if auto && updatedAt}&nbsp;· {m.logs_auto_refresh_hint()}{/if}
			</p>
		{/if}
	{/if}
</div>

<Drawer bind:open={drawerOpen} title={m.logs_drawer_title()} description={selected?.areaName} width="min(560px, 100vw)">
	{#snippet children()}
		{#if selected}
			<div class="drawer-body">
				<div class="row wrap">
					<StatusPill status={selected.status} />
					<span class="subtle small">{formatDateTime(selected.createdAt, { timeStyle: 'medium' })}</span>
					<span class="spacer"></span>
					<Button variant="secondary" size="sm" iconRight="external-link" href={href('/workflows/' + selected.areaId)}>{m.logs_open_workflow()}</Button>
				</div>
				<RunTimeline run={selected} />
			</div>
		{/if}
	{/snippet}
</Drawer>

<style>
	.alert {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		padding: var(--space-3) var(--space-4);
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		color: var(--text-1);
	}
	.alert :global(svg) {
		color: var(--danger);
	}
	.alert p {
		flex: 1;
		margin: 0;
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}
	.toolbar {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.search {
		flex: 1 1 240px;
		max-width: 340px;
	}
	.table-wrap {
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		overflow-x: auto;
	}
	table {
		width: 100%;
		border-collapse: collapse;
		font-size: var(--text-sm);
	}
	.br {
		font-size: var(--text-xs);
	}
	.open .mono {
		font-size: var(--text-xs);
		color: var(--text-2);
	}
	th {
		padding: var(--space-2) var(--space-4);
		text-align: left;
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-3);
		border-bottom: 1px solid var(--line);
		white-space: nowrap;
	}
	td {
		padding: var(--space-2) var(--space-4);
		height: var(--control-lg);
		border-bottom: 1px solid var(--line-faint);
		vertical-align: middle;
	}
	tbody tr {
		cursor: pointer;
		transition: background-color var(--dur-1) var(--ease-out);
	}
	tbody tr:last-child td {
		border-bottom: 0;
	}
	tbody tr:hover,
	tr.sel {
		background: var(--surface-2);
	}
	.num {
		text-align: right;
		white-space: nowrap;
	}
	.open {
		padding: 0;
		background: none;
		border: 0;
		font: inherit;
		color: var(--text-1);
		white-space: nowrap;
		cursor: pointer;
	}
	.wf {
		max-width: 260px;
	}
	.wf a {
		display: block;
		color: var(--text-1);
		text-decoration: none;
	}
	.wf a:hover {
		text-decoration: underline;
		text-underline-offset: 3px;
	}
	.err {
		font-size: var(--text-xs);
		color: var(--text-2);
		max-width: 260px;
		overflow-wrap: anywhere;
	}
	.foot {
		margin: 0;
		font-size: var(--text-xs);
	}
	.small {
		font-size: var(--text-xs);
	}
	.drawer-body {
		display: flex;
		flex-direction: column;
		gap: var(--space-5);
	}
	@media (max-width: 700px) {
		table,
		tbody {
			display: block;
		}
		thead {
			display: none;
		}
		tbody tr {
			display: grid;
			grid-template-columns: auto minmax(0, 1fr) auto;
			grid-template-areas:
				'wf wf wf'
				'status time dur'
				'err err err';
			align-items: center;
			gap: var(--space-1) var(--space-3);
			padding: var(--space-3) var(--space-4);
			border-bottom: 1px solid var(--line-faint);
		}
		tbody tr:last-child {
			border-bottom: 0;
		}
		td {
			display: block;
			padding: 0;
			border: 0;
		}
		td.wf {
			grid-area: wf;
			max-width: none;
			font-weight: var(--weight-medium);
		}
		td.status {
			grid-area: status;
		}
		td.time {
			grid-area: time;
			font-size: var(--text-xs);
			color: var(--text-3);
		}
		td.time .open {
			color: var(--text-3);
		}
		td.num {
			grid-area: dur;
			font-size: var(--text-xs);
		}
		td.hide-sm,
		td.err {
			display: none;
		}
		td.err {
			grid-area: err;
			max-width: none;
		}
		td.err.has {
			display: block;
			margin-top: var(--space-1);
		}
	}
</style>

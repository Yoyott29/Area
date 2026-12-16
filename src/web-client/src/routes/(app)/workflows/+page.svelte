<script>
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { href } from '#lib/nav.js';
	import {
		createWorkflow,
		deleteWorkflow,
		getWorkflow,
		listWorkflows,
		patchWorkflow,
		runWorkflowNow
	} from '#lib/api/workflows.js';
	import { errorMessage, isAbortError } from '#lib/api/client.js';
	import { formatRelative } from '#lib/format.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { isFailedRun } from '#lib/runs/helpers.js';
	import {
		Button,
		EmptyState,
		ErrorState,
		Menu,
		Modal,
		PageMeta,
		SearchInput,
		Segmented,
		ServiceIcon,
		Skeleton,
		StatusPill,
		Switch
	} from '#lib/ui';

	let items = $state.raw([]);
	let status = $state('loading');
	let error = $state.raw(null);
	let query = $state('');
	let filter = $state('all');
	let toDelete = $state.raw(null);
	let deleting = $state(false);
	let runningId = $state(null);

	let controller;
	async function load() {
		controller?.abort();
		controller = new AbortController();
		status = 'loading';
		try {
			catalog.load();
			items = await listWorkflows(controller.signal);
			status = 'ready';
		} catch (err) {
			if (isAbortError(err)) return;
			error = err;
			status = 'error';
		}
	}
	onMount(() => {
		load();
		return () => controller?.abort();
	});

	const failing = (w) => isFailedRun({ status: w.lastRunStatus });
	const triggerLabel = (type) => {
		const found = catalog.findNode(type);
		return found ? `${found.service.display_name} · ${found.node.name}` : (type ?? '');
	};

	const filtered = $derived.by(() => {
		const q = query.trim().toLowerCase();
		return items.filter((w) => {
			if (filter === 'active' && !w.enabled) return false;
			if (filter === 'paused' && w.enabled) return false;
			if (filter === 'failing' && !failing(w)) return false;
			if (!q) return true;
			return (
				w.name.toLowerCase().includes(q) ||
				(w.services ?? []).some((s) => (catalog.service(s)?.display_name ?? s).toLowerCase().includes(q))
			);
		});
	});

	const options = $derived([
		{ value: 'all', label: m.workflows_filter_all() },
		{ value: 'active', label: m.workflows_filter_active() },
		{ value: 'paused', label: m.workflows_filter_paused() },
		{ value: 'failing', label: m.workflows_filter_failing() }
	]);

	function replace(id, changes) {
		items = items.map((w) => (w.id === id ? { ...w, ...changes } : w));
	}

	async function toggle(workflow, enabled) {
		replace(workflow.id, { enabled });
		try {
			await patchWorkflow(workflow.id, { enabled });
			toast.success(enabled ? m.workflows_toast_enabled({ name: workflow.name }) : m.workflows_toast_paused({ name: workflow.name }));
		} catch (err) {
			replace(workflow.id, { enabled: !enabled });
			toast.error(m.workflows_toast_update_failed({ name: workflow.name }), { description: errorMessage(err) });
		}
	}

	async function runNow(workflow) {
		runningId = workflow.id;
		try {
			await runWorkflowNow(workflow.id);
			replace(workflow.id, { lastRunStatus: 'queued', lastRunAt: new Date().toISOString() });
			toast.success(m.workflows_toast_run_started(), { description: m.workflows_toast_run_started_text() });
		} catch (err) {
			toast.error(m.workflows_toast_run_failed(), { description: errorMessage(err) });
		} finally {
			runningId = null;
		}
	}

	async function duplicate(workflow) {
		try {
			const full = await getWorkflow(workflow.id);
			const created = await createWorkflow(`${workflow.name} ${m.workflows_copy_suffix()}`, full.definition);
			toast.success(m.workflows_toast_duplicated());
			await goto(href('/workflows/' + created.id));
		} catch (err) {
			toast.error(m.workflows_toast_duplicate_failed(), { description: errorMessage(err) });
		}
	}

	async function confirmDelete() {
		const target = toDelete;
		if (!target) return;
		deleting = true;
		try {
			await deleteWorkflow(target.id);
			items = items.filter((w) => w.id !== target.id);
			toast.success(m.workflows_toast_deleted({ name: target.name }));
			toDelete = null;
		} catch (err) {
			toast.error(m.workflows_toast_delete_failed(), { description: errorMessage(err) });
		} finally {
			deleting = false;
		}
	}

	const menuItems = (w) => [
		{ label: m.workflows_action_open(), icon: 'eye', href: href('/workflows/' + w.id) },
		{ label: m.workflows_action_edit(), icon: 'pencil', href: href(`/workflows/${w.id}/edit`) },
		{ label: m.workflows_action_canvas(), icon: 'canvas', href: href('/editor/' + w.id) },
		{ separator: true },
		{ label: m.workflows_action_run(), icon: 'play', onselect: () => runNow(w) },
		{ label: m.workflows_action_duplicate(), icon: 'copy', onselect: () => duplicate(w) },
		{ separator: true },
		{ label: m.workflows_action_delete(), icon: 'trash', danger: true, onselect: () => (toDelete = w) }
	];
</script>

<PageMeta title={m.workflows_title()}>
	{#snippet actions()}
		<Button variant="secondary" size="sm" icon="canvas" href={href('/editor/new')}>{m.workflows_open_canvas()}</Button>
		<Button variant="primary" size="sm" icon="plus" href={href('/workflows/new')}>{m.workflows_new()}</Button>
	{/snippet}
</PageMeta>

<div class="page">
	{#if status === 'loading'}
		<div class="list" aria-busy="true">
			{#each [0, 1, 2, 3] as n (n)}
				<div class="row skeleton-row">
					<Skeleton width="72px" height="28px" />
					<Skeleton height="16px" width="55%" />
					<Skeleton height="16px" width="90px" />
				</div>
			{/each}
		</div>
	{:else if status === 'error'}
		<ErrorState {error} onretry={load} />
	{:else if items.length === 0}
		<EmptyState icon="workflow" title={m.workflows_empty_title()} description={m.workflows_empty_text()}>
			{#snippet action()}
				<div class="row">
					<Button variant="primary" icon="plus" href={href('/workflows/new')}>{m.workflows_new()}</Button>
					<Button variant="secondary" icon="canvas" href={href('/editor/new')}>{m.workflows_open_canvas()}</Button>
				</div>
			{/snippet}
		</EmptyState>
	{:else}
		<div class="toolbar">
			<div class="search"><SearchInput bind:value={query} label={m.workflows_search_label()} placeholder={m.workflows_search_placeholder()} shortcut="/" /></div>
			<Segmented bind:value={filter} options={options} label={m.workflows_filter_label()} />
		</div>

		{#if filtered.length === 0}
			<EmptyState icon="search" title={m.workflows_empty_filtered_title()} description={m.workflows_empty_filtered_text()} />
		{:else}
			<ul class="list" aria-label={m.workflows_list_label()}>
				{#each filtered as w (w.id)}
					<li class="row" class:paused={!w.enabled}>
						<div class="icons" aria-hidden="true">
							{#each (w.services ?? []).slice(0, 2) as s, i (s)}
								<span class="stack-item" style:z-index={2 - i}><ServiceIcon service={catalog.service(s) ?? { name: s }} size="md" /></span>
							{/each}
							{#if (w.services ?? []).length > 2}<span class="more">+{w.services.length - 2}</span>{/if}
						</div>
						<div class="main">
							<a class="name truncate" href={href('/workflows/' + w.id)}>{w.name}</a>
							<span class="trigger truncate subtle mono">{triggerLabel(w.triggerType)} · {m.workflows_nodes_count({ count: w.nodeCount })}</span>
						</div>
						<div class="last">
							{#if w.lastRunStatus}
								{#if w.lastRunStatus === 'succeeded'}
									<span class="subtle when">{m.common_status_succeeded()}</span>
								{:else}
									<StatusPill status={w.lastRunStatus} size="sm" />
								{/if}
								<span class="subtle when mono">{formatRelative(w.lastRunAt)}</span>
							{:else}
								<span class="subtle when">{m.workflows_never_run()}</span>
							{/if}
						</div>
						<div class="controls">
							<Switch size="sm" checked={w.enabled} aria-label={m.workflows_toggle_label({ name: w.name })} onchange={(v) => toggle(w, v)} />
							<Menu label={m.common_more_actions()} items={menuItems(w)} size="sm" />
						</div>
					</li>
				{/each}
			</ul>
		{/if}
	{/if}
</div>

<Modal open={!!toDelete} title={m.workflows_delete_title()} size="sm" onclose={() => (toDelete = null)}>
	{#snippet children()}
		<p class="muted">{m.workflows_delete_text({ name: toDelete?.name ?? '' })}</p>
	{/snippet}
	{#snippet footer()}
		<Button variant="ghost" onclick={() => (toDelete = null)}>{m.common_cancel()}</Button>
		<Button variant="danger" icon="trash" loading={deleting} onclick={confirmDelete}>{m.common_delete()}</Button>
	{/snippet}
</Modal>

<style>
	.toolbar {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.search {
		flex: 1 1 260px;
		max-width: 380px;
	}
	.list {
		list-style: none;
		margin: 0;
		padding: 0;
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		overflow: clip;
	}
	.row {
		display: grid;
		grid-template-columns: 84px minmax(0, 1fr) minmax(150px, auto) auto;
		align-items: center;
		gap: var(--space-4);
		padding: var(--space-3) var(--space-4);
		border-bottom: 1px solid var(--line-faint);
		transition: background-color var(--dur-1) var(--ease-out);
	}
	.row:last-child {
		border-bottom: 0;
	}
	.row:hover {
		background: var(--surface-2);
	}
	.skeleton-row {
		grid-template-columns: 92px 1fr 90px;
	}
	.row.paused .main,
	.row.paused .icons {
		opacity: 0.6;
	}
	.icons {
		display: flex;
		align-items: center;
		min-width: 0;
	}
	.stack-item {
		display: flex;
		margin-left: var(--space-1);
		border-radius: var(--radius-sm);
	}
	.stack-item:first-child {
		margin-left: 0;
	}
	.more {
		margin-left: var(--space-1);
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.main {
		display: flex;
		flex-direction: column;
		gap: 2px;
		min-width: 0;
	}
	.name {
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		color: var(--text-1);
		text-decoration: none;
		width: fit-content;
		max-width: 100%;
	}
	.name:hover {
		text-decoration: underline;
		text-underline-offset: 3px;
	}
	.trigger {
		font-size: var(--text-xs);
	}
	.last {
		display: flex;
		align-items: center;
		gap: var(--space-2);
	}
	.when {
		font-size: var(--text-xs);
		white-space: nowrap;
	}
	.last {
		justify-content: flex-end;
	}
	.controls {
		display: flex;
		align-items: center;
		gap: var(--space-2);
	}
	@media (max-width: 760px) {
		.row {
			grid-template-columns: auto minmax(0, 1fr) auto;
			grid-template-areas:
				'icons main controls'
				'last last last';
			gap: var(--space-2) var(--space-3);
		}
		.icons {
			grid-area: icons;
		}
		.main {
			grid-area: main;
		}
		.controls {
			grid-area: controls;
		}
		.last {
			grid-area: last;
			justify-content: flex-start;
		}
		.skeleton-row {
			grid-template-columns: 72px 1fr 90px;
			grid-template-areas: none;
		}
	}
</style>

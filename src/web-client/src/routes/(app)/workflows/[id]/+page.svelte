<script>
	import { untrack } from 'svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { PUBLIC_API_URL } from '$app/env/public';
	import { m } from '#lib/paraglide/messages.js';
	import { href } from '#lib/nav.js';
	import {
		deleteWorkflow,
		getWorkflow,
		listWorkflowRuns,
		patchWorkflow,
		runWorkflowNow,
		updateWorkflow
	} from '#lib/api/workflows.js';
	import { ApiError, errorMessage, isAbortError } from '#lib/api/client.js';
	import { formatRelative } from '#lib/format.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import FlowTree from '#lib/runs/FlowTree.svelte';
	import RunRow from '#lib/runs/RunRow.svelte';
	import { isActiveRun, normalizeDefinition } from '#lib/runs/helpers.js';
	import {
		Badge,
		Button,
		Card,
		EmptyState,
		ErrorState,
		Icon,
		IconButton,
		Modal,
		PageMeta,
		Skeleton,
		StatusPill,
		Switch,
		Tabs
	} from '#lib/ui';

	const id = $derived(page.params.id);

	let workflow = $state.raw(null);
	let runs = $state.raw([]);
	let status = $state('loading');
	let error = $state.raw(null);
	let tab = $state('overview');
	let name = $state('');
	let confirmDelete = $state(false);
	let deleting = $state(false);
	let running = $state(false);
	let savingSettings = $state(false);
	let runsError = $state.raw(null);

	let controller;
	async function load(target) {
		controller?.abort();
		controller = new AbortController();
		const { signal } = controller;
		status = 'loading';
		catalog.load();
		try {
			const [w, r] = await Promise.all([getWorkflow(target, signal), listWorkflowRuns(target, { limit: 50, signal })]);
			workflow = w;
			runs = r;
			name = w.name;
			status = 'ready';
		} catch (err) {
			if (isAbortError(err)) return;
			error = err;
			status = 'error';
		}
	}

	$effect(() => {
		const target = id;
		untrack(() => load(target));
		return () => controller?.abort();
	});

	async function refreshRuns() {
		try {
			runs = await listWorkflowRuns(id, { limit: 50 });
			runsError = null;
		} catch (err) {
			if (!isAbortError(err)) runsError = err;
		}
	}

	const hasActive = $derived(runs.some(isActiveRun));
	$effect(() => {
		if (!hasActive || status !== 'ready') return;
		const timer = setInterval(refreshRuns, 5000);
		return () => clearInterval(timer);
	});

	const graph = $derived(normalizeDefinition(workflow?.definition));
	const triggerNode = $derived(graph.nodes.get('trigger') ?? [...graph.nodes.values()][0]);
	const isWebhook = $derived(String(triggerNode?.type ?? '').startsWith('webhook.'));
	const webhookUrl = $derived(`${(PUBLIC_API_URL ?? '').replace(/\/+$/, '')}/hooks/${id}`);
	const settings = $derived(workflow?.definition?.settings ?? {});
	const finished = $derived(runs.filter((r) => !isActiveRun(r)));
	const successRate = $derived(finished.length ? Math.round((finished.filter((r) => r.status === 'succeeded').length / finished.length) * 100) : null);

	const tabs = $derived([
		{ id: 'overview', label: m.workflows_tab_overview(), icon: 'eye' },
		{ id: 'runs', label: m.workflows_tab_runs(), icon: 'history', count: runs.length || undefined },
		{ id: 'settings', label: m.workflows_tab_settings(), icon: 'sliders' }
	]);

	async function rename() {
		const next = name.trim();
		if (!workflow || !next || next === workflow.name) {
			name = workflow?.name ?? name;
			return;
		}
		try {
			workflow = { ...workflow, ...(await patchWorkflow(id, { name: next })), definition: workflow.definition };
			name = workflow.name;
			toast.success(m.workflows_renamed());
		} catch (err) {
			name = workflow.name;
			toast.error(m.workflows_rename_failed(), { description: errorMessage(err) });
		}
	}

	async function setEnabled(enabled) {
		const previous = workflow;
		workflow = { ...workflow, enabled };
		try {
			await patchWorkflow(id, { enabled });
			toast.success(enabled ? m.workflows_toast_enabled({ name: workflow.name }) : m.workflows_toast_paused({ name: workflow.name }));
		} catch (err) {
			workflow = previous;
			toast.error(m.workflows_toast_update_failed({ name: previous.name }), { description: errorMessage(err) });
		}
	}

	async function runNow() {
		running = true;
		try {
			await runWorkflowNow(id);
			toast.success(m.workflows_toast_run_started(), { description: m.workflows_toast_run_started_text() });
			await refreshRuns();
			tab = 'runs';
		} catch (err) {
			toast.error(m.workflows_toast_run_failed(), { description: errorMessage(err) });
		} finally {
			running = false;
		}
	}

	async function saveSetting(key, value) {
		const previous = workflow;
		workflow = { ...workflow, definition: { ...workflow.definition, settings: { ...settings, [key]: value } } };
		savingSettings = true;
		try {
			const fresh = await getWorkflow(id);
			const definition = { ...fresh.definition, settings: { ...(fresh.definition.settings ?? {}), [key]: value } };
			const saved = await updateWorkflow(id, fresh.name, definition);
			workflow = { ...workflow, definition, updatedAt: saved?.updatedAt ?? workflow.updatedAt };
			toast.success(m.workflows_settings_saved());
		} catch (err) {
			workflow = previous;
			toast.error(m.workflows_settings_failed(), { description: errorMessage(err) });
		} finally {
			savingSettings = false;
		}
	}

	async function remove() {
		deleting = true;
		try {
			await deleteWorkflow(id);
			toast.success(m.workflows_toast_deleted({ name: workflow.name }));
			await goto(href('/workflows'));
		} catch (err) {
			toast.error(m.workflows_toast_delete_failed(), { description: errorMessage(err) });
			deleting = false;
		}
	}

	async function copyWebhook() {
		try {
			await navigator.clipboard.writeText(webhookUrl);
			toast.success(m.common_copied());
		} catch {
			toast.error(m.common_copy_failed());
		}
	}

	const notFound = $derived(error instanceof ApiError && error.status === 404);
</script>

<PageMeta
	title={workflow?.name ?? m.workflows_detail_title()}
	breadcrumbs={[{ label: m.nav_workflows(), href: href('/workflows') }]}
/>

<div class="page">
	{#if status === 'loading'}
		<div class="stack" aria-busy="true">
			<Skeleton height="36px" width="40%" />
			<Skeleton height="34px" width="260px" />
			<Skeleton height="180px" />
		</div>
	{:else if status === 'error'}
		{#if notFound}
			<EmptyState icon="workflow" title={m.workflows_detail_not_found()} tone="danger">
				{#snippet action()}<Button variant="secondary" icon="chevron-left" href={href('/workflows')}>{m.nav_workflows()}</Button>{/snippet}
			</EmptyState>
		{:else}
			<ErrorState {error} onretry={() => load(id)} />
		{/if}
	{:else if workflow}
		<header class="head">
			<input
				class="name-input"
				bind:value={name}
				aria-label={m.workflows_rename_label()}
				maxlength="120"
				onblur={rename}
				onkeydown={(e) => {
					if (e.key === 'Enter') e.currentTarget.blur();
					if (e.key === 'Escape') {
						name = workflow.name;
						e.currentTarget.blur();
					}
				}}
			/>
			<StatusPill status={workflow.enabled ? 'enabled' : 'paused'} />
			<div class="actions">
				<Switch checked={workflow.enabled} aria-label={m.workflows_toggle_label({ name: workflow.name })} onchange={setEnabled} />
				<Button variant="secondary" size="sm" icon="play" loading={running} onclick={runNow}>{m.workflows_action_run()}</Button>
				<Button variant="secondary" size="sm" icon="pencil" href={href(`/workflows/${id}/edit`)}>{m.workflows_action_edit()}</Button>
				<Button variant="secondary" size="sm" icon="canvas" href={href('/editor/' + id)}>{m.workflows_action_canvas()}</Button>
				<IconButton icon="trash" label={m.workflows_action_delete()} variant="danger-ghost" onclick={() => (confirmDelete = true)} />
			</div>
		</header>

		<Tabs items={tabs} bind:value={tab} label={m.workflows_tabs_label()}>
			{#snippet panel(active)}
				{#if active === 'overview'}
					<div class="overview">
						<section class="section">
							<div class="section-head">
								<h2 class="section-title">{m.workflows_overview_flow()}</h2>
								<p>{m.workflows_overview_flow_hint()}</p>
							</div>
							<Card>
								{#if triggerNode}
									<FlowTree {graph} id={triggerNode.id} kind="trigger" />
								{/if}
							</Card>
						</section>

						<div class="side">
							<section class="section">
								<div class="section-head"><h2 class="section-title">{m.workflows_overview_stats()}</h2></div>
								<Card>
									<dl class="stats">
										<div><dt>{m.workflows_stat_runs()}</dt><dd class="tabular">{runs.length}</dd></div>
										<div><dt>{m.workflows_stat_success()}</dt><dd class="tabular">{successRate == null ? '—' : successRate + ' %'}</dd></div>
										<div>
											<dt>{m.workflows_stat_last()}</dt>
											<dd>
												{#if workflow.lastRunStatus}<StatusPill status={workflow.lastRunStatus} size="sm" /> <span class="subtle small mono">{formatRelative(workflow.lastRunAt)}</span>{:else}—{/if}
											</dd>
										</div>
									</dl>
									{#if runs.length}<p class="subtle small sample">{m.workflows_stat_sample({ count: runs.length })}</p>{/if}
								</Card>
							</section>

							<section class="section">
								<div class="section-head"><h2 class="section-title">{m.workflows_overview_settings()}</h2></div>
								<div class="row wrap">
									{#if settings.retryOnFailure}<Badge icon="retry">{m.workflows_chip_retry()}</Badge>{/if}
									{#if settings.notifyOnFailure}<Badge icon="mail">{m.workflows_chip_notify()}</Badge>{/if}
									{#if !settings.retryOnFailure && !settings.notifyOnFailure}<p class="muted small">{m.workflows_chip_none()}</p>{/if}
								</div>
							</section>

							{#if isWebhook}
								<section class="section">
									<div class="section-head">
										<h2 class="section-title">{m.workflows_webhook_title()}</h2>
										<p>{m.workflows_webhook_hint()}</p>
									</div>
									<div class="webhook">
										<code class="mono truncate" title={webhookUrl}>{webhookUrl}</code>
										<IconButton icon="copy" label={m.workflows_webhook_copy()} size="sm" onclick={copyWebhook} />
									</div>
								</section>
							{/if}
						</div>
					</div>
				{:else if active === 'runs'}
					{#if runs.length === 0}
						<EmptyState icon="history" title={m.workflows_runs_empty_title()} description={m.workflows_runs_empty_text()}>
							{#snippet action()}<Button variant="primary" icon="play" loading={running} onclick={runNow}>{m.workflows_action_run()}</Button>{/snippet}
						</EmptyState>
					{:else}
						{#if runsError}<ErrorState size="sm" error={runsError} onretry={refreshRuns} />{/if}
						<p class="live subtle small" aria-live="polite">
							{#if hasActive}<Icon name="refresh" size={12} /> {m.workflows_runs_refreshing()}{:else}{m.workflows_runs_count({ count: runs.length })}{/if}
						</p>
						<ul class="runs">
							{#each runs as run (run.id)}<RunRow {run} />{/each}
						</ul>
					{/if}
				{:else}
					<section class="section settings">
						<div class="section-head">
							<h2 class="section-title">{m.workflows_settings_title()}</h2>
							<p>{m.workflows_settings_hint()}</p>
						</div>
						<Card>
							<div class="stack">
								<Switch checked={!!settings.retryOnFailure} disabled={savingSettings} label={m.workflows_settings_retry()} description={m.workflows_settings_retry_text()} onchange={(v) => saveSetting('retryOnFailure', v)} />
								<Switch checked={!!settings.notifyOnFailure} disabled={savingSettings} label={m.workflows_settings_notify()} description={m.workflows_settings_notify_text()} onchange={(v) => saveSetting('notifyOnFailure', v)} />
							</div>
						</Card>
						<Card tone="danger" title={m.workflows_danger_title()} description={m.workflows_danger_text()}>
							<div class="row"><Button variant="danger" icon="trash" onclick={() => (confirmDelete = true)}>{m.common_delete()}</Button></div>
						</Card>
					</section>
				{/if}
			{/snippet}
		</Tabs>
	{/if}
</div>

<Modal open={confirmDelete} title={m.workflows_delete_title()} size="sm" onclose={() => (confirmDelete = false)}>
	{#snippet children()}<p class="muted">{m.workflows_delete_text({ name: workflow?.name ?? '' })}</p>{/snippet}
	{#snippet footer()}
		<Button variant="ghost" onclick={() => (confirmDelete = false)}>{m.common_cancel()}</Button>
		<Button variant="danger" icon="trash" loading={deleting} onclick={remove}>{m.common_delete()}</Button>
	{/snippet}
</Modal>

<style>
	.head {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.name-input {
		flex: 0 1 auto;
		field-sizing: content;
		max-width: 100%;
		min-width: 160px;
		padding: var(--space-1) var(--space-3);
		min-height: var(--control-md);
		font: inherit;
		font-size: var(--text-lg);
		font-weight: var(--weight-medium);
		color: var(--text-1);
		background: transparent;
		border: 1px solid transparent;
		border-radius: var(--radius);
		transition: border-color var(--dur-1) var(--ease-out), background-color var(--dur-1) var(--ease-out);
	}
	.name-input:hover {
		border-color: var(--line-hover);
	}
	.name-input:focus-visible {
		background: var(--surface-1);
		border-color: var(--line-hover);
	}
	.actions {
		display: flex;
		margin-left: auto;
		align-items: center;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.overview {
		display: grid;
		grid-template-columns: minmax(0, 1fr) minmax(260px, 340px);
		gap: var(--space-8);
		padding-top: var(--space-6);
		align-items: start;
	}
	.side {
		display: flex;
		flex-direction: column;
		gap: var(--space-6);
	}
	.stats {
		display: grid;
		grid-template-columns: repeat(3, minmax(0, 1fr));
		gap: var(--space-3);
		margin: 0;
	}
	dt {
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	dd {
		margin: 2px 0 0;
		font-size: var(--text-lg);
		font-weight: var(--weight-medium);
		font-variant-numeric: tabular-nums;
		display: flex;
		align-items: center;
		gap: var(--space-2);
		flex-wrap: wrap;
	}
	.small {
		font-size: var(--text-xs);
		font-weight: var(--weight-regular);
	}
	.sample {
		margin: var(--space-3) 0 0;
	}
	.webhook {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		padding: var(--space-2) var(--space-3);
		background: var(--surface-2);
		border: 1px solid var(--line);
		border-radius: var(--radius);
	}
	.webhook code {
		flex: 1;
		font-size: var(--text-xs);
		color: var(--text-1);
	}
	.live {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		margin: var(--space-4) 0 var(--space-2);
	}
	.runs {
		list-style: none;
		margin: 0;
		padding: 0;
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		overflow: clip;
	}
	.settings {
		padding-top: var(--space-6);
		max-width: var(--page-narrow);
	}
	@media (max-width: 900px) {
		.overview {
			grid-template-columns: minmax(0, 1fr);
		}
	}
</style>

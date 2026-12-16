<script>
	import { m } from '#lib/paraglide/messages.js';
	import { formatDateTime, formatDuration, formatRelative } from '#lib/format.js';
	import { Icon, StatusPill } from '#lib/ui';
	import RunTimeline from './RunTimeline.svelte';
	import { durationMs, failedStep, isFailedRun } from './helpers.js';

	/** @type {{ run: any }} Expandable run row used on the workflow detail page. */
	let { run } = $props();
	let open = $state(false);
	const uid = $props.id();
	const duration = $derived(durationMs(run));
	const failed = $derived(failedStep(run));
	const steps = $derived(run.steps?.length ?? 0);
</script>

<li class="run" class:failed={isFailedRun(run)}>
	<button type="button" class="summary" aria-expanded={open} aria-controls="run-{uid}" onclick={() => (open = !open)}>
		<Icon name={open ? 'chevron-down' : 'chevron-right'} size={14} />
		<StatusPill status={run.status} size="sm" />
		<span class="when mono" title={formatDateTime(run.createdAt, { timeStyle: 'medium' })}>{formatRelative(run.createdAt)}</span>
		{#if run.errorCode}
			<span class="err mono truncate">{failed ? failed.nodeId + ' · ' : ''}{run.errorCode}</span>
		{:else}
			<span class="meta subtle truncate">{steps === 1 ? m.workflows_run_step_one({ count: 1 }) : m.workflows_run_step_many({ count: steps })}</span>
		{/if}
		<span class="spacer"></span>
		<span class="dur tabular subtle mono">{duration != null ? formatDuration(duration) : ''}</span>
	</button>
	{#if open}
		<div class="detail" id="run-{uid}">
			<RunTimeline {run} />
		</div>
	{/if}
</li>

<style>
	.run {
		border-bottom: 1px solid var(--line-faint);
	}
	.summary {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		width: 100%;
		padding: var(--space-3) var(--space-4);
		background: none;
		border: 0;
		font: inherit;
		color: var(--text-1);
		text-align: left;
		cursor: pointer;
	}
	.summary:hover {
		background: var(--surface-2);
	}
	.when {
		font-size: var(--text-xs);
		color: var(--text-2);
		white-space: nowrap;
	}
	.err {
		font-size: var(--text-xs);
		color: var(--text-2);
		min-width: 0;
	}
	.meta,
	.dur {
		font-size: var(--text-xs);
	}
	.detail {
		padding: var(--space-2) var(--space-4) var(--space-4) var(--space-10);
	}
</style>

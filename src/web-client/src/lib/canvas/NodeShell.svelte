<script>
	import { Handle, Position } from '@xyflow/svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { formatDuration } from '#lib/format.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { durationMs } from '#lib/runs/helpers.js';
	import { Icon, ServiceIcon } from '#lib/ui';
	import { getEditor, titleOf } from './editor.svelte.js';

	/**
	 * @type {{ id: string, selected?: boolean, kind: 'trigger'|'action'|'condition'|'code',
	 *   target?: boolean, branches?: boolean, body?: import('svelte').Snippet }}
	 * Shared look of every canvas node: icon, service, title, id, validation dot, run badge, handles.
	 */
	let { id, selected = false, kind, target = true, branches = false, body } = $props();

	const ed = getEditor();
	const node = $derived(ed.byId.get(id));
	const info = $derived(node?.type ? catalog.findNode(node.type) : null);
	const title = $derived(node ? titleOf(node) : '');
	const service = $derived(info?.service?.display_name ?? '');
	const flagged = $derived(ed.issuesOf(id).length > 0);
	const invalid = $derived(ed.nodeInvalid(id));
	const runStatus = $derived(ed.runStatus(id));
	const step = $derived(ed.stepsById.get(id));
	const duration = $derived(step ? durationMs(step) : null);
	const flagText = $derived(flagged ? ed.issuesOf(id)[0].message : '');

	const BADGE_ICON = { succeeded: 'check', failed: 'x', running: 'refresh', skipped: 'minus' };
	const statusText = $derived(runStatus ? (runStatus === 'pending' ? m.common_status_queued() : { succeeded: m.common_status_succeeded(), failed: m.common_status_failed(), running: m.common_status_running(), skipped: m.common_status_skipped(), unknown: m.common_status_unknown() }[runStatus] ?? runStatus) : '');
	const badgeText = $derived(runStatus === 'failed' ? (step?.errorMessage || step?.errorCode || statusText) : duration !== null ? formatDuration(duration) : statusText);

	function add(branch = null) {
		ed.select(id);
		ed.openPicker('action', id, branch);
	}
</script>

{#snippet quickAdd(branch)}
	<button
		type="button"
		class={['qa', 'nodrag', 'nopan', { empty: ed.outgoing(id, branch) === 0 }]}
		aria-label={branch === 'then' ? m.editor_add_after_then({ title }) : branch === 'else' ? m.editor_add_after_else({ title }) : m.editor_add_after({ title })}
		title={m.editor_add_next()}
		onclick={() => add(branch)}
	>
		<Icon name="plus" size={12} stroke={2.4} />
	</button>
{/snippet}

<div class={['shell', `kind-${kind}`, { selected, invalid }, runStatus && `run-${runStatus}`]} title={flagText || undefined}>
	{#if target}
		<Handle type="target" position={Position.Left} id="in" aria-label={m.editor_handle_in({ title })} />
	{/if}

	<div class="head">
		<ServiceIcon service={info?.service} name={service} size="md" />
		<div class="titles">
			<span class="svc">{service || m.editor_node_empty_service()}</span>
			<span class="title">{title}</span>
		</div>
		{#if flagged}
			<span class={['flag', { bad: invalid }]} role="img" aria-label={m.editor_needs_attention()}><Icon name="alert-circle" size={14} /></span>
		{/if}
	</div>

	{#if body}<div class="body">{@render body()}</div>{/if}

	<div class="foot">
		<code>{id}</code>
		{#if runStatus && runStatus !== 'pending'}
			<button type="button" class={['run', 'nodrag', 'nopan', runStatus]} title={badgeText} aria-label={m.editor_run_details({ title, status: statusText })} onclick={() => (ed.runOpen = true)}>
				<Icon name={BADGE_ICON[runStatus] ?? 'help-circle'} size={11} stroke={2.4} />
				<span class="truncate">{badgeText}</span>
			</button>
		{/if}
	</div>

	{#if branches}
		<div class="branches">
			{#each [['then', m.common_branch_then()], ['else', m.common_branch_else()]] as [branch, text] (branch)}
				<div class={['branch', branch]}>
					<span class="pill">{text}</span>
					<Handle type="source" position={Position.Right} id={branch} aria-label={m.editor_handle_branch({ branch: text, title })} />
					{@render quickAdd(branch)}
				</div>
			{/each}
		</div>
	{:else}
		<Handle type="source" position={Position.Right} id="out" aria-label={m.editor_handle_out({ title })} />
		{@render quickAdd(null)}
	{/if}
</div>

<style>
	.shell {
		position: relative;
		width: 232px;
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		padding: var(--space-3);
		background: var(--surface-1);
		border: 1px solid var(--line-strong);
		border-radius: var(--radius);
		color: var(--text-1);
		cursor: grab;
		transition:
			border-color var(--dur-1) var(--ease-out),
			opacity var(--dur-2) var(--ease-out);
	}
	.shell:hover {
		border-color: var(--line-hover);
	}
	/* rack ear: a 2px rail on the left edge marks the module kind */
	.shell::before {
		content: '';
		position: absolute;
		left: -1px;
		top: 12px;
		bottom: 12px;
		width: 2px;
		border-radius: 0 2px 2px 0;
		background: var(--line-hover);
	}
	.kind-trigger {
		border-color: var(--accent-line);
	}
	.kind-trigger::before {
		background: var(--accent);
	}
	.shell.selected,
	.shell.selected:hover {
		border-color: var(--accent);
		outline: 1px solid var(--accent);
	}
	.shell.invalid {
		border-color: var(--danger);
	}
	.shell.invalid.selected {
		outline-color: var(--accent);
	}
	.run-succeeded {
		border-color: var(--line-hover);
	}
	.run-succeeded::before {
		background: var(--success);
	}
	.run-failed {
		border-color: var(--danger);
	}
	.run-failed::before {
		background: var(--danger);
	}
	.run-running::before {
		background: var(--info);
	}
	.run-skipped,
	.run-pending {
		opacity: 0.5;
	}

	.head {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		min-width: 0;
	}
	.titles {
		display: flex;
		flex-direction: column;
		min-width: 0;
		flex: 1;
	}
	.svc {
		font-size: var(--text-xs);
		color: var(--text-3);
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}
	.title {
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		line-height: var(--leading-tight);
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}
	.flag {
		display: inline-flex;
		color: var(--warning);
	}
	.flag.bad {
		color: var(--danger);
	}
	.body {
		font-size: var(--text-xs);
		color: var(--text-2);
		background: var(--bg);
		border: 1px solid var(--line-faint);
		border-radius: var(--radius-sm);
		padding: var(--space-1) var(--space-2);
		min-width: 0;
	}
	.foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: var(--space-2);
		min-height: 20px;
	}
	code {
		font-family: var(--font-mono);
		font-size: 11px;
		color: var(--text-3);
	}
	.run {
		display: inline-flex;
		align-items: center;
		gap: 4px;
		max-width: 150px;
		padding: 0 var(--space-1);
		height: 20px;
		border-radius: var(--radius-sm);
		border: 1px solid var(--line);
		background: transparent;
		font-family: var(--font-mono);
		font-size: 11px;
		cursor: pointer;
		color: var(--text-2);
	}
	.run.succeeded {
		color: var(--success);
	}
	.run.failed {
		color: var(--danger);
		border-color: var(--danger-line);
	}
	.run.running {
		color: var(--info);
	}

	/* "+" quick-add next to the source jack */
	.qa {
		position: absolute;
		right: -40px;
		top: 50%;
		translate: 0 -50%;
		display: grid;
		place-items: center;
		width: 20px;
		height: 20px;
		padding: 0;
		border-radius: var(--radius-sm);
		border: 1px solid var(--line-strong);
		background: var(--surface-1);
		color: var(--text-2);
		cursor: pointer;
		opacity: 0;
		transition:
			opacity var(--dur-1) var(--ease-out),
			background-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out);
	}
	.shell:hover .qa,
	.shell.selected .qa,
	.shell:focus-within .qa,
	.qa.empty {
		opacity: 1;
	}
	.qa:hover,
	.qa:focus-visible {
		background: var(--surface-3);
		color: var(--text-1);
	}

	.branches {
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
		margin-right: calc(-1 * var(--space-3));
	}
	.branch {
		position: relative;
		display: flex;
		justify-content: flex-end;
		align-items: center;
		height: 24px;
		padding-right: var(--space-4);
	}
	.pill {
		font-size: 11px;
		font-weight: var(--weight-medium);
		color: var(--text-3);
	}
	.then .pill {
		color: var(--branch-then);
	}
	.else .pill {
		color: var(--branch-else);
	}
	.branch .qa {
		right: -40px;
	}

	@media (prefers-reduced-motion: reduce) {
		.shell,
		.qa {
			transition: none;
		}
	}
</style>

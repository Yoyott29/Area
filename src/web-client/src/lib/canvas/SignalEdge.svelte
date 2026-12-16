<script>
	import { BaseEdge, EdgeLabel, getBezierPath } from '@xyflow/svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { Icon } from '#lib/ui';
	import { getEditor } from './editor.svelte.js';

	let { id, sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition, data, selected = false, target } = $props();

	const ed = getEditor();
	let hover = $state(false);
	const [path, labelX, labelY] = $derived(getBezierPath({ sourceX, sourceY, targetX, targetY, sourcePosition, targetPosition, curvature: 0.35 }));
	const branch = $derived(data?.branch ?? null);
	const taken = $derived(ed.run && !ed.testing && ['succeeded', 'failed', 'running'].includes(ed.runStatus(target)));
	const dimmed = $derived(ed.run && !ed.testing && !taken);
</script>

<BaseEdge {id} {path} interactionWidth={24} onpointerenter={() => (hover = true)} onpointerleave={() => (hover = false)} class={['signal-edge', branch, { selected, flowing: ed.testing, taken, dimmed }]} />

<EdgeLabel x={labelX} y={labelY} class="edge-label">
	<div class={['pillbar', branch, { selected, hover }]}>
		{#if branch}<span class="pill">{branch === 'then' ? m.common_branch_then() : m.common_branch_else()}</span>{/if}
		<button type="button" class="del nodrag nopan" aria-label={m.editor_edge_delete()} title={m.editor_edge_delete()} onclick={() => ed.removeEdge(id)}>
			<Icon name="x" size={11} stroke={2.4} />
		</button>
	</div>
</EdgeLabel>

<style>
	.pillbar {
		display: inline-flex;
		align-items: center;
		gap: 4px;
		pointer-events: auto;
	}
	.pill {
		font-size: 11px;
		font-weight: var(--weight-medium);
		padding: 0 var(--space-1);
		line-height: 16px;
		border-radius: var(--radius-sm);
		border: 1px solid var(--line);
		background: var(--bg);
		color: var(--text-3);
	}
	.then .pill {
		color: var(--branch-then);
	}
	.else .pill {
		color: var(--branch-else);
	}
	.del {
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
			opacity var(--dur-1) var(--ease-out);
	}
	.pillbar:hover .del,
	.pillbar.selected .del,
	.pillbar.hover .del,
	.del:focus-visible {
		opacity: 1;
	}
	.del:hover {
		background: var(--danger);
		color: var(--on-danger);
		border-color: var(--danger);
	}
	:global(.signal-edge.svelte-flow__edge-path) {
		stroke: var(--line-hover);
		stroke-width: 1.5;
		transition: stroke var(--dur-fast) var(--ease-out);
	}
	:global(.signal-edge.then.svelte-flow__edge-path) {
		stroke: var(--branch-then);
		opacity: 0.8;
	}
	:global(.signal-edge.else.svelte-flow__edge-path) {
		stroke: var(--branch-else);
		opacity: 0.8;
	}
	:global(.signal-edge.selected.svelte-flow__edge-path) {
		stroke: var(--text-1);
		stroke-width: 2;
		opacity: 1;
	}
	:global(.signal-edge.dimmed.svelte-flow__edge-path) {
		opacity: 0.25;
	}
	:global(.signal-edge.taken.svelte-flow__edge-path) {
		stroke-width: 2.5;
		opacity: 1;
	}
	/* the one live signal: orange, only while a test run is flowing */
	:global(.signal-edge.flowing.svelte-flow__edge-path) {
		stroke: var(--accent);
		opacity: 1;
		stroke-dasharray: 6 6;
		animation: signal-flow 0.8s linear infinite;
	}
	@keyframes signal-flow {
		to {
			stroke-dashoffset: -12;
		}
	}
	@media (prefers-reduced-motion: reduce) {
		:global(.signal-edge.flowing.svelte-flow__edge-path) {
			animation: none;
		}
		.del {
			transition: none;
		}
	}
</style>

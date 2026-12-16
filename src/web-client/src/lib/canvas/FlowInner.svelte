<script>
	import '@xyflow/svelte/dist/style.css';
	import { tick } from 'svelte';
	import { Background, BackgroundVariant, Controls, MiniMap, SvelteFlow, useSvelteFlow } from '@xyflow/svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { Button, Icon } from '#lib/ui';
	import { TRIGGER_ID } from '#lib/workflow/model.js';
	import { getEditor } from './editor.svelte.js';
	import SignalEdge from './SignalEdge.svelte';
	import ActionNode from './nodes/ActionNode.svelte';
	import CodeNode from './nodes/CodeNode.svelte';
	import ConditionNode from './nodes/ConditionNode.svelte';
	import TriggerNode from './nodes/TriggerNode.svelte';

	const ed = getEditor();
	const flow = useSvelteFlow();
	const nodeTypes = { trigger: TriggerNode, action: ActionNode, condition: ConditionNode, code: CodeNode };
	const edgeTypes = { signal: SignalEdge };
	const NODE_W = 232;
	const NODE_H = 96;
	let wrap = $state();

	ed.flow = {
		fitView: (options) => flow.fitView({ padding: 0.2, minZoom: 0.6, maxZoom: 1.1, duration: 300, ...options }),
		async reveal(id) {
			await tick();
			await new Promise((resolve) => requestAnimationFrame(resolve));
			const node = flow.getNode(id);
			if (!node || !wrap) return;
			if (ed.nodes.length === 1) {
				flow.setCenter(node.position.x + NODE_W / 2, node.position.y + NODE_H / 2, { zoom: 1, duration: 300 });
				return;
			}
			const rect = wrap.getBoundingClientRect();
			const topLeft = flow.flowToScreenPosition(node.position);
			const zoom = flow.getZoom();
			const margin = 80;
			const outside = topLeft.x < rect.left + margin || topLeft.y < rect.top + margin || topLeft.x + NODE_W * zoom > rect.right - margin || topLeft.y + NODE_H * zoom > rect.bottom - margin;
			if (outside) flow.setCenter(node.position.x + NODE_W / 2, node.position.y + NODE_H / 2, { zoom, duration: 300 });
		}
	};
	$effect(() => () => (ed.flow = null));

	const isValidConnection = (connection) => connection.source !== connection.target && connection.target !== TRIGGER_ID;

	function onbeforeconnect(connection) {
		ed.connect(connection);
		return false;
	}

	// Dropping a connection on empty canvas opens the picker to add a node there.
	function onconnectend(_event, state) {
		if (!state?.fromNode || state.toNode || state.isValid) return;
		const handle = state.fromHandle?.id;
		const from = ed.byId.get(state.fromNode.id);
		if (!from || state.fromHandle?.type !== 'source') return;
		ed.openPicker('action', from.id, handle === 'then' || handle === 'else' ? handle : null);
	}

	function dragover(event) {
		if (!event.dataTransfer?.types.includes('application/x-area-node')) return;
		event.preventDefault();
		event.dataTransfer.dropEffect = 'copy';
	}

	function drop(event) {
		const type = event.dataTransfer?.getData('application/x-area-node');
		if (!type) return;
		event.preventDefault();
		const point = flow.screenToFlowPosition({ x: event.clientX, y: event.clientY });
		ed.addNode(type, { position: { x: point.x - NODE_W / 2, y: point.y - NODE_H / 2 }, connect: false });
	}

	const MINIMAP_COLORS = { trigger: 'var(--accent)', condition: 'var(--text-2)', code: 'var(--text-2)', action: 'var(--text-3)' };
</script>

<!-- svelte-ignore a11y_no_static_element_interactions -->
<div class="canvas" bind:this={wrap} ondragover={dragover} ondrop={drop} aria-label={m.editor_canvas_label()}>
	<SvelteFlow
		bind:nodes={ed.flowNodes}
		bind:edges={ed.flowEdges}
		{nodeTypes}
		{edgeTypes}
		fitView
		fitViewOptions={{ padding: 0.2, minZoom: 0.6, maxZoom: 1.1 }}
		minZoom={0.2}
		maxZoom={1.8}
		deleteKey={null}
		{isValidConnection}
		{onbeforeconnect}
		{onconnectend}
		ondelete={({ nodes, edges }) => ed.applyDeletion(nodes, edges)}
		proOptions={{ hideAttribution: true }}
		connectionRadius={28}
		defaultEdgeOptions={{ type: 'signal' }}
	>
		<Background variant={BackgroundVariant.Dots} gap={22} size={1.4} patternColor="var(--line-strong)" />
		<Controls showLock={false} position="bottom-left" fitViewOptions={{ padding: 0.2, minZoom: 0.6, maxZoom: 1.1, duration: 300 }} aria-label={m.editor_controls()} />
		<MiniMap pannable zoomable position="bottom-right" ariaLabel={m.editor_minimap()} nodeColor={(node) => MINIMAP_COLORS[node.type] ?? 'var(--text-3)'} nodeStrokeWidth={0} />
	</SvelteFlow>

	{#if ed.nodes.length === 0}
		<div class="cta">
			<div class="card">
				<span class="glyph" aria-hidden="true"><Icon name="zap" size={22} /></span>
				<h2>{m.editor_cta_title()}</h2>
				<p>{m.editor_cta_text()}</p>
				<Button variant="primary" icon="plus" onclick={() => ed.openPicker('trigger')}>{m.wf_choose_trigger()}</Button>
			</div>
		</div>
	{/if}
</div>

<style>
	.canvas {
		position: relative;
		width: 100%;
		height: 100%;
		min-width: 0;
		background: var(--bg);
	}
	.canvas :global(.svelte-flow) {
		--xy-background-color: var(--bg);
		--xy-edge-stroke: var(--line-hover);
		--xy-edge-stroke-selected: var(--accent);
		--xy-connectionline-stroke: var(--accent);
		--xy-connectionline-stroke-width: 2;
		--xy-handle-background-color: var(--bg);
		--xy-handle-border-color: var(--text-3);
		--xy-selection-background-color: transparent;
		--xy-selection-border: 1px solid var(--accent-line);
		--xy-minimap-background-color: var(--surface-1);
		--xy-minimap-mask-background-color: color-mix(in srgb, var(--bg) 70%, transparent);
		--xy-minimap-mask-stroke-color: var(--line-hover);
		--xy-minimap-mask-stroke-width: 1;
		--xy-controls-button-background-color: var(--surface-1);
		--xy-controls-button-background-color-hover: var(--surface-2);
		--xy-controls-button-color: var(--text-2);
		--xy-controls-button-color-hover: var(--text-1);
		--xy-controls-button-border-color: var(--line);
		--xy-edge-label-background-color: transparent;
		--xy-edge-label-color: var(--text-1);
		font-family: var(--font-sans);
	}
	.canvas :global(.svelte-flow__node) {
		cursor: default;
		outline: none;
	}
	.canvas :global(.svelte-flow__node:focus-visible > .shell) {
		outline: 2px solid var(--focus-ring);
		outline-offset: 3px;
	}
	/* port jack: ring + centre pin */
	.canvas :global(.svelte-flow__handle) {
		width: 12px;
		height: 12px;
		border: 2px solid var(--text-3);
		background: var(--bg);
		transition:
			border-color var(--dur-1) var(--ease-out),
			background-color var(--dur-1) var(--ease-out);
	}
	.canvas :global(.svelte-flow__handle)::after {
		content: '';
		position: absolute;
		inset: 2px;
		border-radius: 50%;
		background: var(--text-3);
		pointer-events: none;
	}
	.canvas :global(.svelte-flow__handle:hover),
	.canvas :global(.svelte-flow__handle.connectingfrom),
	.canvas :global(.svelte-flow__handle.connectionindicator:not(.connectingfrom)) {
		border-color: var(--text-1);
	}
	.canvas :global(.svelte-flow__handle:hover)::after,
	.canvas :global(.svelte-flow__handle.connectingfrom)::after {
		background: var(--text-1);
	}
	.canvas :global(.svelte-flow__handle[data-handleid='then']),
	.canvas :global(.svelte-flow__handle[data-handleid='then'])::after {
		border-color: var(--branch-then);
	}
	.canvas :global(.svelte-flow__handle[data-handleid='then'])::after {
		background: var(--branch-then);
	}
	.canvas :global(.svelte-flow__handle[data-handleid='else']) {
		border-color: var(--branch-else);
	}
	.canvas :global(.svelte-flow__handle[data-handleid='else'])::after {
		background: var(--branch-else);
	}
	/* base.css caps svg at max-width 100%; the edge layer is 0px wide, which would collapse every edge. */
	.canvas :global(.svelte-flow__edges svg),
	.canvas :global(.svelte-flow__edge-wrapper) {
		max-width: none;
	}
	.canvas :global(.svelte-flow__panel) {
		margin: var(--space-3);
	}
	.canvas :global(.svelte-flow__controls) {
		border: 1px solid var(--line);
		border-radius: var(--radius);
		overflow: hidden;
	}
	.canvas :global(.svelte-flow__controls-button) {
		border-bottom: 1px solid var(--line);
	}
	.canvas :global(.svelte-flow__minimap) {
		border: 1px solid var(--line);
		border-radius: var(--radius);
		overflow: hidden;
	}
	@media (max-width: 700px) {
		.canvas :global(.svelte-flow__minimap) {
			display: none;
		}
	}
	.canvas :global(.svelte-flow__edge-label) {
		background: transparent;
		padding: 0;
	}
	.canvas :global(.svelte-flow__selection) {
		border-radius: var(--radius-sm);
	}

	.cta {
		position: absolute;
		inset: 0;
		display: grid;
		place-items: center;
		pointer-events: none;
		z-index: 5;
	}
	.card {
		pointer-events: auto;
		display: flex;
		flex-direction: column;
		align-items: center;
		gap: var(--space-3);
		max-width: 340px;
		padding: var(--space-6);
		text-align: center;
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
	}
	.glyph {
		display: grid;
		place-items: center;
		width: 48px;
		height: 48px;
		border-radius: var(--radius-lg);
		background: var(--surface-3);
		color: var(--text-2);
		border: 1px solid var(--line);
	}
	h2 {
		margin: 0;
		font-size: var(--text-lg);
		font-weight: var(--weight-medium);
	}
	p {
		margin: 0 0 var(--space-2);
		font-size: var(--text-sm);
		color: var(--text-2);
		text-wrap: balance;
	}
	@media (prefers-reduced-motion: reduce) {
		.canvas :global(.svelte-flow__handle) {
			transition: none;
		}
	}
</style>

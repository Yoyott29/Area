<script>
	import { m } from '#lib/paraglide/messages.js';
	import { catalog, operatorLabel, UNARY_OPERATORS, CONDITION_TYPE } from '#lib/state/catalog.svelte.js';
	import { Icon, ServiceIcon } from '#lib/ui';
	import { humanize } from '#lib/workflow/model.js';
	import Self from './FlowTree.svelte';

	/** @type {{ graph: { nodes: Map<string, any>, edges: any[] }, id: string, seen?: Set<string>, kind?: string }} */
	let { graph, id, seen = new Set(), kind } = $props();

	// Mark visited so a merge point renders once and later parents show a reference.
	seen.add(id);

	const node = $derived(graph.nodes.get(id));
	const found = $derived(node ? catalog.findNode(node.type) : null);
	const isCondition = $derived(node?.type === CONDITION_TYPE);
	const out = $derived(graph.edges.filter((e) => e.from === id));
	const thenEdges = $derived(out.filter((e) => e.branch === 'then'));
	const elseEdges = $derived(out.filter((e) => e.branch === 'else'));
	const next = $derived(isCondition ? [] : out);

	function summary(n) {
		const p = n?.params ?? {};
		if (n?.type !== CONDITION_TYPE) return n?.label || '';
		if (p.mode === 'code') return m.workflows_flow_code();
		const rules = p.rules ?? (p.operator ? [p] : []);
		const first = rules[0];
		if (!first) return '';
		const text = `${first.left ?? ''} ${operatorLabel(first.operator)}${UNARY_OPERATORS.has(first.operator) ? '' : ' ' + (first.right ?? '')}`.trim();
		return rules.length > 1 ? `${text} +${rules.length - 1}` : text;
	}

</script>

{#snippet child(edgeTo)}
	{#if seen.has(edgeTo)}
		<div class="chip ref"><Icon name="link" size={14} /> {m.workflows_flow_see({ id: edgeTo })}</div>
	{:else}
		<Self {graph} id={edgeTo} {seen} />
	{/if}
{/snippet}

{#snippet lane(edges, tone, label)}
	<div class="lane {tone}">
		<span class="lane-label">{label}</span>
		{#if edges.length === 0}
			<p class="empty subtle">{m.workflows_flow_empty_branch()}</p>
		{:else}
			{#each edges as e (e.to)}{@render child(e.to)}{/each}
		{/if}
	</div>
{/snippet}

<div class="node">
	<div class="chip" class:trigger={kind === 'trigger'} class:cond={isCondition}>
		{#if found}
			<ServiceIcon service={found.service} size="sm" />
		{:else}
			<Icon name="box" size={16} />
		{/if}
		<div class="text">
			<span class="title truncate">{node?.label || (node?.type ? humanize(node.type) : m.workflows_flow_unknown())}</span>
			<span class="sub truncate subtle">
				{found && !isCondition ? found.service.display_name : ''}{summary(node) && found && !isCondition ? ' · ' : ''}{summary(node)}
			</span>
		</div>
		<span class="id mono subtle">{id}</span>
	</div>

	{#if isCondition}
		<div class="split">
			{@render lane(thenEdges, 'then', m.workflows_flow_then())}
			{@render lane(elseEdges, 'else', m.workflows_flow_else())}
		</div>
	{:else if next.length}
		<div class="chain">
			{#each next as e (e.to)}
				<span class="link" aria-hidden="true"></span>
				{@render child(e.to)}
			{/each}
		</div>
	{/if}
</div>

<style>
	.node {
		display: flex;
		flex-direction: column;
		align-items: flex-start;
		min-width: 0;
	}
	.chip {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		padding: var(--space-2) var(--space-3);
		background: var(--surface-2);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		min-width: 0;
		width: 320px;
		max-width: 100%;
	}
	.chip.trigger {
		border-color: var(--node-trigger);
	}
	.chip.cond {
		border-color: var(--node-logic);
	}
	.chip.ref {
		font-size: var(--text-xs);
		color: var(--text-3);
		border-style: dashed;
		background: transparent;
	}
	.text {
		display: flex;
		flex-direction: column;
		min-width: 0;
		flex: 1;
	}
	.title {
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		color: var(--text-1);
	}
	.sub,
	.id {
		font-size: var(--text-xs);
	}
	.chain {
		display: flex;
		flex-direction: column;
		align-items: flex-start;
	}
	.link {
		display: block;
		width: 1px;
		height: var(--space-4);
		margin-left: var(--space-5);
		background: var(--line-strong);
	}
	.split {
		display: grid;
		grid-template-columns: minmax(0, 1fr);
		gap: var(--space-4);
		margin: var(--space-4) 0 0 var(--space-5);
	}
	.lane {
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
		padding-left: var(--space-4);
		border-left: 1px solid var(--line-strong);
		min-width: 0;
	}
	.lane.then {
		border-color: var(--branch-then);
	}
	.lane.else {
		border-color: var(--branch-else);
	}
	.lane-label {
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-2);
	}
	.empty {
		margin: 0;
		font-size: var(--text-xs);
	}
</style>

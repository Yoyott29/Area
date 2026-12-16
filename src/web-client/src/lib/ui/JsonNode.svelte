<script>
	import { m } from '#lib/paraglide/messages.js';
	import Icon from './Icon.svelte';
	import JsonNode from './JsonNode.svelte';

	/** @type {{ value: any, name: string|number|null, depth: number, expandDepth: number, last: boolean }} Internal: one JSON line or subtree. */
	let { value, name, depth, expandDepth, last } = $props();

	const isArray = $derived(Array.isArray(value));
	const isContainer = $derived(value !== null && typeof value === 'object');
	const entries = $derived(isContainer ? Object.entries(value) : []);
	// Initial state only: the user toggles it afterwards.
	// svelte-ignore state_referenced_locally
	let open = $state(depth < expandDepth);
	const key = $derived(name === null ? m.common_json_root() : String(name));
	const summary = $derived(
		isArray ? m.common_json_items({ count: entries.length }) : m.common_json_keys({ count: entries.length })
	);
	const kind = $derived(value === null ? 'null' : typeof value);
</script>

{#if isContainer && entries.length}
	<div role="treeitem" aria-expanded={open} aria-selected="false" class="node">
		<button
			type="button"
			class="toggle"
			aria-label={open ? m.common_json_collapse({ key }) : m.common_json_expand({ key })}
			onclick={() => (open = !open)}
		>
			<Icon name={open ? 'chevron-down' : 'chevron-right'} size={12} />
		</button>
		{#if name !== null}<span class="key">{typeof name === 'number' ? name : JSON.stringify(name)}</span><span class="punct">: </span>{/if}
		<span class="punct">{isArray ? '[' : '{'}</span>
		{#if open}
			<div class="children" role="group">
				{#each entries as [childKey, child], index (childKey)}
					<JsonNode
						value={child}
						name={isArray ? Number(childKey) : childKey}
						depth={depth + 1}
						{expandDepth}
						last={index === entries.length - 1}
					/>
				{/each}
			</div>
			<span class="punct close">{isArray ? ']' : '}'}{last ? '' : ','}</span>
		{:else}
			<span class="summary">{summary}</span><span class="punct">{isArray ? ']' : '}'}{last ? '' : ','}</span>
		{/if}
	</div>
{:else}
	<div role="treeitem" aria-selected="false" class="node leaf">
		{#if name !== null}<span class="key">{typeof name === 'number' ? name : JSON.stringify(name)}</span><span class="punct">: </span>{/if}
		{#if isContainer}
			<span class="punct">{isArray ? '[]' : '{}'}</span>
		{:else}
			<span class={['val', kind]}>{kind === 'string' ? JSON.stringify(value) : String(value)}</span>
		{/if}{#if !last}<span class="punct">,</span>{/if}
	</div>
{/if}

<style>
	.node {
		position: relative;
		overflow-wrap: anywhere;
	}
	.leaf {
		padding-left: 18px;
	}
	.node > .toggle {
		position: relative;
	}
	.toggle {
		display: inline-grid;
		place-items: center;
		width: 18px;
		height: 18px;
		margin: 0;
		padding: 0;
		border: 0;
		border-radius: var(--radius-xs);
		background: none;
		color: var(--text-3);
		cursor: pointer;
		vertical-align: -3px;
	}
	.toggle:hover {
		color: var(--text-1);
		background: var(--surface-3);
	}
	.children {
		margin-left: 8px;
		padding-left: 10px;
		border-left: 1px solid var(--line);
	}
	.close {
		padding-left: 18px;
	}
	.key {
		color: var(--text-1);
	}
	.punct {
		color: var(--text-3);
	}
	.summary {
		margin: 0 var(--space-1);
		color: var(--text-3);
		font-style: italic;
	}
	.string {
		color: var(--success);
	}
	.number {
		color: var(--accent-text);
	}
	.boolean {
		color: var(--info);
	}
	.null,
	.undefined {
		color: var(--text-3);
	}
</style>

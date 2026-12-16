<script>
	import { m } from '#lib/paraglide/messages.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import IconButton from './IconButton.svelte';
	import JsonNode from './JsonNode.svelte';

	/**
	 * @type {{ value: any, expandDepth?: number, copy?: boolean, maxHeight?: string, class?: any }}
	 * Read-only pretty JSON: collapsible objects/arrays (keyboard accessible), mono, copy button.
	 * `expandDepth` is how many levels start open.
	 */
	let { value, expandDepth = 2, copy = true, maxHeight, class: className } = $props();

	async function copyJson() {
		try {
			await navigator.clipboard.writeText(JSON.stringify(value, null, 2) ?? String(value));
			toast.success(m.common_copied());
		} catch {
			toast.error(m.common_copy_failed());
		}
	}
</script>

<div class={['json-view', className]} style:max-height={maxHeight}>
	{#if copy}
		<div class="copy">
			<IconButton icon="copy" label={m.common_json_copy()} size="sm" variant="secondary" onclick={copyJson} />
		</div>
	{/if}
	<div class="tree" role="tree" aria-label="JSON">
		<JsonNode {value} name={null} depth={0} {expandDepth} last />
	</div>
</div>

<style>
	.json-view {
		position: relative;
		overflow: auto;
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-1);
		padding: var(--space-3);
		font-family: var(--font-mono);
		font-size: var(--text-sm);
		line-height: 1.6;
		font-variant-ligatures: none;
	}
	.copy {
		position: sticky;
		top: 0;
		float: right;
		z-index: var(--z-base);
		margin: calc(var(--space-1) * -1) calc(var(--space-1) * -1) 0 var(--space-2);
	}
</style>

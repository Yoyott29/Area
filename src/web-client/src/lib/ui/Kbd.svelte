<script>
	/** @type {{ keys?: string[], children?: import('svelte').Snippet, class?: any }} */
	let { keys, children, class: className } = $props();
</script>

{#if keys}
	<span class={['kbd-group', className]}>
		{#each keys as key, index (index)}<kbd>{key}</kbd>{/each}
	</span>
{:else}
	<kbd class={className}>{@render children?.()}</kbd>
{/if}

<style>
	.kbd-group {
		display: inline-flex;
		gap: 3px;
	}

	kbd {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		min-width: 20px;
		height: 20px;
		padding: 0 5px;
		border: 1px solid var(--line-strong);
		border-bottom-width: 2px;
		border-radius: var(--radius-xs);
		background: var(--surface-2);
		color: var(--text-2);
		font-family: var(--font-mono);
		font-size: var(--text-2xs);
		line-height: 1;
	}
</style>

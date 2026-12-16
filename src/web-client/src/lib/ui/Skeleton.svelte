<script>
	/**
	 * @type {{ width?: string, height?: string, radius?: string, lines?: number, circle?: boolean, class?: any }}
	 * Decorative placeholder: pair it with an aria-busy container or a status message.
	 */
	let { width = '100%', height = '14px', radius = 'var(--radius-sm)', lines = 1, circle = false, class: className } = $props();
</script>

{#if lines > 1}
	<span class={['skeleton-lines', className]} aria-hidden="true">
		{#each Array.from({ length: lines }, (_, index) => index) as index (index)}
			<span class="skeleton" style:width={index === lines - 1 ? '62%' : width} style:height style:border-radius={radius}></span>
		{/each}
	</span>
{:else}
	<span
		class={['skeleton', className]}
		aria-hidden="true"
		style:width={circle ? height : width}
		style:height
		style:border-radius={circle ? '50%' : radius}
	></span>
{/if}

<style>
	.skeleton-lines {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		width: 100%;
	}

	.skeleton {
		display: block;
		flex: none;
		background: var(--surface-3);
		animation: breathe 1.6s var(--ease-in-out) infinite alternate;
	}

	@keyframes breathe {
		from {
			opacity: 0.5;
		}
		to {
			opacity: 1;
		}
	}
</style>

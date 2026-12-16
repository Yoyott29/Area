<script>
	/** @type {{ size?: number, label?: string, class?: any }} Pass `label` when the spinner is the only loading cue. */
	let { size = 16, label, class: className } = $props();
</script>

<span class={['spinner', className]} style:--size="{size}px" role={label ? 'status' : undefined}>
	<svg viewBox="0 0 24 24" width={size} height={size} aria-hidden="true" focusable="false">
		<circle cx="12" cy="12" r="9" fill="none" stroke="currentColor" stroke-width="2.25" opacity="0.2" />
		<path d="M21 12a9 9 0 0 0-9-9" fill="none" stroke="currentColor" stroke-width="2.25" stroke-linecap="round" />
	</svg>
	{#if label}<span class="sr-only">{label}</span>{/if}
</span>

<style>
	.spinner {
		display: inline-flex;
		width: var(--size);
		height: var(--size);
		flex: none;
	}

	svg {
		animation: spin 0.7s linear infinite;
	}

	@keyframes spin {
		to {
			transform: rotate(360deg);
		}
	}

	@media (prefers-reduced-motion: reduce) {
		svg {
			animation-duration: 1.6s !important;
			animation-iteration-count: infinite !important;
		}
	}
</style>

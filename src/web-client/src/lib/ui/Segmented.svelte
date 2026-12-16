<script>
	import Icon from './Icon.svelte';

	/**
	 * @type {{ value?: any, options: Array<{ value: any, label: string, icon?: string, ariaLabel?: string }>,
	 *   label: string, size?: 'sm'|'md', iconOnly?: boolean, onchange?: (value: any) => void, class?: any }}
	 * A small group of toggle buttons (aria-pressed), e.g. list/grid views or FR/EN.
	 */
	let { value = $bindable(), options, label, size = 'md', iconOnly = false, onchange, class: className } = $props();

	function select(next) {
		if (next === value) return;
		value = next;
		onchange?.(next);
	}
</script>

<div class={['segmented', size, className]} role="group" aria-label={label}>
	{#each options as option (option.value)}
		<button
			type="button"
			aria-pressed={option.value === value}
			aria-label={option.ariaLabel ?? (iconOnly ? option.label : undefined)}
			title={iconOnly ? option.label : undefined}
			onclick={() => select(option.value)}
		>
			{#if option.icon}<Icon name={option.icon} size={14} />{/if}
			{#if !iconOnly}<span>{option.label}</span>{/if}
		</button>
	{/each}
</div>

<style>
	.segmented {
		display: inline-flex;
		align-items: center;
		gap: 2px;
		padding: 2px;
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-1);
	}

	button {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		gap: 6px;
		min-width: 28px;
		height: 28px;
		padding: 0 var(--space-2);
		border-radius: var(--radius-sm);
		color: var(--text-3);
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		transition:
			background-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out);
	}

	.sm button {
		height: 22px;
		min-width: 24px;
		font-size: var(--text-xs);
	}

	button:hover {
		color: var(--text-1);
	}

	button[aria-pressed='true'] {
		background: var(--surface-3);
		color: var(--text-1);
		box-shadow: 0 0 0 1px var(--line-strong);
	}

	button:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 1px;
		border-radius: var(--radius-sm);
	}
</style>

<script>
	import Icon from './Icon.svelte';

	/**
	 * @type {{
	 *   items: Array<{ id: string, label: string, icon?: string, count?: number, disabled?: boolean }>,
	 *   value?: string, label: string, size?: 'sm'|'md',
	 *   onchange?: (id: string) => void,
	 *   panel?: import('svelte').Snippet<[string]>, class?: any
	 * }}
	 * WAI-ARIA tabs with roving tabindex (←/→/Home/End, automatic activation).
	 * `panel(activeId)` renders the tabpanel; omit it to use the tabs as a view switcher only.
	 */
	let { items, value = $bindable(), label, size = 'md', onchange, panel, class: className } = $props();

	const uid = $props.id();
	const active = $derived(value ?? items.find((item) => !item.disabled)?.id);
	let buttons = $state({});

	function select(id) {
		if (id === value) return;
		value = id;
		onchange?.(id);
	}

	function onKeydown(event) {
		const enabled = items.filter((item) => !item.disabled);
		const index = enabled.findIndex((item) => item.id === active);
		let next;
		if (event.key === 'ArrowRight') next = enabled[(index + 1) % enabled.length];
		else if (event.key === 'ArrowLeft') next = enabled[(index - 1 + enabled.length) % enabled.length];
		else if (event.key === 'Home') next = enabled[0];
		else if (event.key === 'End') next = enabled[enabled.length - 1];
		if (!next) return;
		event.preventDefault();
		select(next.id);
		buttons[next.id]?.focus();
	}
</script>

<div class={['tabs', size, className]}>
	<div class="tablist" role="tablist" aria-label={label} tabindex="-1" onkeydown={onKeydown}>
		{#each items as item (item.id)}
			<button
				bind:this={buttons[item.id]}
				type="button"
				role="tab"
				id="tab-{uid}-{item.id}"
				aria-selected={item.id === active}
				aria-controls={panel ? `panel-${uid}` : undefined}
				tabindex={item.id === active ? 0 : -1}
				disabled={item.disabled}
				onclick={() => select(item.id)}
			>
				{#if item.icon}<Icon name={item.icon} size={14} />{/if}
				<span>{item.label}</span>
				{#if item.count !== undefined}<span class="count">{item.count}</span>{/if}
			</button>
		{/each}
	</div>
	{#if panel}
		<div class="tabpanel" role="tabpanel" id="panel-{uid}" aria-labelledby="tab-{uid}-{active}" tabindex="0">
			{@render panel(active)}
		</div>
	{/if}
</div>

<style>
	.tabs {
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
		min-width: 0;
	}

	.tablist {
		display: flex;
		gap: var(--space-1);
		border-bottom: 1px solid var(--line);
		overflow-x: auto;
		scrollbar-width: none;
	}

	.tablist:focus {
		outline: none;
	}

	button {
		position: relative;
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		height: 36px;
		padding: 0 var(--space-3);
		color: var(--text-3);
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		white-space: nowrap;
		transition: color var(--dur-1) var(--ease-out);
	}

	.sm button {
		height: 28px;
		font-size: var(--text-sm);
		padding: 0 var(--space-2);
	}

	button:hover:not(:disabled) {
		color: var(--text-1);
	}

	button[aria-selected='true'] {
		color: var(--text-1);
	}

	button[aria-selected='true']::after {
		content: '';
		position: absolute;
		left: var(--space-2);
		right: var(--space-2);
		bottom: -1px;
		height: 2px;
		background: var(--text-1);
	}

	button:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: -4px;
		border-radius: var(--radius);
	}

	button:disabled {
		opacity: 0.45;
	}

	.count {
		color: var(--text-3);
		font-family: var(--font-mono);
		font-size: var(--text-xs);
		font-variant-numeric: tabular-nums;
	}

	.tabpanel:focus-visible {
		outline-offset: 4px;
	}
</style>

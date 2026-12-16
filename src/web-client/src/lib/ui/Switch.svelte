<script>
	/**
	 * @type {{
	 *   checked?: boolean, label?: string, description?: string, size?: 'sm'|'md',
	 *   disabled?: boolean, onchange?: (checked: boolean) => void, class?: any, [key: string]: any
	 * }}
	 * role="switch". Without a visible `label`, pass `aria-label`.
	 */
	let {
		checked = $bindable(false),
		label,
		description,
		size = 'md',
		disabled = false,
		onchange,
		class: className,
		...rest
	} = $props();

	const uid = $props.id();

	function toggle() {
		checked = !checked;
		onchange?.(checked);
	}
</script>

<span class={['switch-row', size, { disabled }, className]}>
	<button
		type="button"
		role="switch"
		class="switch"
		aria-checked={checked}
		aria-labelledby={label ? `switch-${uid}-label` : undefined}
		aria-describedby={description ? `switch-${uid}-desc` : undefined}
		{disabled}
		onclick={toggle}
		{...rest}
	>
		<span class="thumb"></span>
	</button>
	{#if label || description}
		<span class="switch-text">
			{#if label}
				<!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
				<span class="switch-label" id="switch-{uid}-label" onclick={() => !disabled && toggle()}>{label}</span>
			{/if}
			{#if description}<span class="switch-desc" id="switch-{uid}-desc">{description}</span>{/if}
		</span>
	{/if}
</span>

<style>
	.switch-row {
		display: inline-flex;
		align-items: flex-start;
		gap: var(--space-3);
	}

	.switch {
		--w: 36px;
		--h: 20px;
		position: relative;
		flex: none;
		width: var(--w);
		height: var(--h);
		border-radius: var(--radius-full);
		background: var(--surface-4);
		border: 1px solid var(--line-strong);
		transition:
			background-color var(--dur-2) var(--ease-out),
			border-color var(--dur-2) var(--ease-out);
	}

	.sm .switch {
		--w: 28px;
		--h: 16px;
	}

	.thumb {
		position: absolute;
		top: 1px;
		left: 1px;
		width: calc(var(--h) - 4px);
		height: calc(var(--h) - 4px);
		border-radius: 50%;
		background: var(--text-2);
		transition:
			transform var(--dur-2) var(--ease-out),
			background-color var(--dur-2) var(--ease-out);
	}

	.switch[aria-checked='true'] {
		background: var(--primary);
		border-color: var(--primary);
	}

	.switch[aria-checked='true'] .thumb {
		transform: translateX(calc(var(--w) - var(--h)));
		background: var(--on-primary);
	}

	.switch:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
		border-radius: var(--radius-full);
	}

	.switch:disabled {
		opacity: 0.5;
	}

	.switch-text {
		display: flex;
		flex-direction: column;
		gap: 2px;
		padding-top: 1px;
	}

	.switch-label {
		color: var(--text-1);
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		line-height: 1.3;
		cursor: pointer;
		user-select: none;
	}

	.disabled .switch-label {
		cursor: not-allowed;
		opacity: 0.6;
	}

	.switch-desc {
		color: var(--text-3);
		font-size: var(--text-sm);
	}
</style>

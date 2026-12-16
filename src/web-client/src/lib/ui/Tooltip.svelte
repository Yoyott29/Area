<script>
	/**
	 * @type {{ text: string, placement?: 'top'|'bottom'|'left'|'right', children: import('svelte').Snippet<[{ 'aria-describedby': string }]>, class?: any }}
	 * Shows on hover and keyboard focus, hides on Escape. Spread the snippet argument on the trigger
	 * to announce the text as a description:
	 * <Tooltip text="Runs every 5 min">{#snippet children(tip)}<button {...tip}>…</button>{/snippet}</Tooltip>
	 * (IconButton already has its own tooltip.)
	 */
	let { text, placement = 'top', children, class: className } = $props();

	const uid = $props.id();
	let dismissed = $state(false);
</script>

<!-- svelte-ignore a11y_no_static_element_interactions -->
<span
	class={['tooltip-wrap', className]}
	class:dismissed
	onkeydown={(event) => {
		if (event.key === 'Escape') dismissed = true;
	}}
	onpointerleave={() => (dismissed = false)}
	onfocusout={() => (dismissed = false)}
>
	{@render children({ 'aria-describedby': `tip-${uid}` })}
	<span class="tooltip" role="tooltip" id="tip-{uid}" data-placement={placement}>{text}</span>
</span>

<style>
	.tooltip-wrap {
		position: relative;
		display: inline-flex;
	}

	.tooltip {
		position: absolute;
		z-index: var(--z-tooltip);
		left: 50%;
		bottom: calc(100% + 6px);
		translate: -50% 2px;
		width: max-content;
		max-width: 280px;
		padding: 5px 9px;
		border-radius: var(--radius-sm);
		background: var(--surface-inverse);
		color: var(--text-inverse);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		line-height: 1.4;
		pointer-events: none;
		opacity: 0;
		visibility: hidden;
		transition:
			opacity var(--dur-1) var(--ease-out),
			translate var(--dur-1) var(--ease-out),
			visibility 0s linear var(--dur-1);
	}

	.tooltip[data-placement='bottom'] {
		bottom: auto;
		top: calc(100% + 6px);
		translate: -50% -2px;
	}

	.tooltip[data-placement='right'] {
		bottom: auto;
		top: 50%;
		left: calc(100% + 8px);
		translate: -2px -50%;
	}

	.tooltip[data-placement='left'] {
		bottom: auto;
		top: 50%;
		left: auto;
		right: calc(100% + 8px);
		translate: 2px -50%;
	}

	.tooltip-wrap:hover .tooltip,
	.tooltip-wrap:focus-within .tooltip {
		opacity: 1;
		visibility: visible;
		translate: -50% 0;
		transition-delay: 300ms, 300ms, 0s;
	}

	.tooltip-wrap:hover .tooltip[data-placement='right'],
	.tooltip-wrap:focus-within .tooltip[data-placement='right'],
	.tooltip-wrap:hover .tooltip[data-placement='left'],
	.tooltip-wrap:focus-within .tooltip[data-placement='left'] {
		translate: 0 -50%;
	}

	.dismissed .tooltip {
		opacity: 0 !important;
		visibility: hidden !important;
	}
</style>

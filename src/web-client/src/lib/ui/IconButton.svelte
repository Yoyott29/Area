<script>
	import Icon from './Icon.svelte';
	import Spinner from './Spinner.svelte';

	/**
	 * @type {{
	 *   icon: string, label: string,
	 *   variant?: 'ghost'|'secondary'|'primary'|'danger-ghost', size?: 'sm'|'md'|'lg',
	 *   tooltip?: boolean, tooltipPlacement?: 'top'|'bottom'|'left'|'right',
	 *   pressed?: boolean, loading?: boolean, disabled?: boolean, href?: string,
	 *   class?: any, [key: string]: any
	 * }}
	 * `label` is required: it is the accessible name and the tooltip text.
	 */
	let {
		icon,
		label,
		variant = 'ghost',
		size = 'md',
		tooltip = true,
		tooltipPlacement = 'top',
		pressed,
		loading = false,
		disabled = false,
		href,
		class: className,
		...rest
	} = $props();

	const iconSize = $derived(size === 'lg' ? 20 : size === 'sm' ? 14 : 16);
	const classes = $derived(['icon-btn', variant, size, className]);
</script>

{#snippet inner()}
	{#if loading}<Spinner size={iconSize} />{:else}<Icon name={icon} size={iconSize} />{/if}
	{#if tooltip}<span class="tip" data-placement={tooltipPlacement} aria-hidden="true">{label}</span>{/if}
{/snippet}

{#if href && !disabled}
	<a class={classes} {href} aria-label={label} {...rest}>{@render inner()}</a>
{:else}
	<button
		class={classes}
		type="button"
		aria-label={label}
		aria-pressed={pressed}
		aria-busy={loading || undefined}
		disabled={disabled || loading}
		{...rest}
	>
		{@render inner()}
	</button>
{/if}

<style>
	.icon-btn {
		position: relative;
		display: inline-flex;
		align-items: center;
		justify-content: center;
		flex: none;
		width: var(--control-md);
		height: var(--control-md);
		border: 1px solid transparent;
		border-radius: var(--radius);
		color: var(--text-2);
		background: transparent;
		transition:
			background-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out),
			border-color var(--dur-1) var(--ease-out);
	}

	.icon-btn:hover:not(:disabled) {
		background: var(--surface-3);
		color: var(--text-1);
	}

	.icon-btn:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
		border-radius: var(--radius);
	}

	.icon-btn:disabled {
		opacity: 0.45;
		cursor: not-allowed;
	}

	.icon-btn[aria-pressed='true'] {
		background: var(--surface-3);
		color: var(--text-1);
		box-shadow: inset 0 0 0 1px var(--line-strong);
	}

	.sm {
		width: var(--control-sm);
		height: var(--control-sm);
		border-radius: var(--radius-sm);
	}

	.lg {
		width: var(--control-lg);
		height: var(--control-lg);
	}

	.secondary {
		background: var(--surface-2);
		border-color: var(--line-strong);
	}

	.primary {
		background: var(--primary);
		color: var(--on-primary);
	}

	.primary:hover:not(:disabled) {
		background: var(--primary-hover);
		color: var(--on-primary);
	}

	.danger-ghost:hover:not(:disabled) {
		background: var(--danger-soft);
		color: var(--danger);
	}

	/* CSS tooltip, duplicated from aria-label (hidden from assistive tech) */
	.tip {
		position: absolute;
		z-index: var(--z-tooltip);
		left: 50%;
		bottom: calc(100% + 6px);
		translate: -50% 2px;
		padding: 4px 8px;
		border-radius: var(--radius-sm);
		background: var(--surface-inverse);
		color: var(--text-inverse);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		line-height: 1.3;
		white-space: nowrap;
		pointer-events: none;
		opacity: 0;
		transition:
			opacity var(--dur-1) var(--ease-out),
			translate var(--dur-1) var(--ease-out);
	}

	.tip[data-placement='bottom'] {
		bottom: auto;
		top: calc(100% + 6px);
		translate: -50% -2px;
	}

	.tip[data-placement='right'] {
		bottom: auto;
		left: calc(100% + 8px);
		top: 50%;
		translate: -2px -50%;
	}

	.tip[data-placement='left'] {
		bottom: auto;
		left: auto;
		right: calc(100% + 8px);
		top: 50%;
		translate: 2px -50%;
	}

	.icon-btn:hover .tip,
	.icon-btn:focus-visible .tip {
		opacity: 1;
		transition-delay: 350ms;
	}

	.icon-btn:hover .tip[data-placement],
	.icon-btn:focus-visible .tip[data-placement] {
		translate: -50% 0;
	}

	.icon-btn:hover .tip[data-placement='right'],
	.icon-btn:focus-visible .tip[data-placement='right'],
	.icon-btn:hover .tip[data-placement='left'],
	.icon-btn:focus-visible .tip[data-placement='left'] {
		translate: 0 -50%;
	}

	@media (hover: none) {
		.tip {
			display: none;
		}
	}
</style>

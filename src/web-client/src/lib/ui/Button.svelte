<script>
	import Icon from './Icon.svelte';
	import Spinner from './Spinner.svelte';

	/**
	 * @type {{
	 *   variant?: 'primary'|'secondary'|'ghost'|'danger'|'danger-ghost',
	 *   size?: 'sm'|'md'|'lg',
	 *   icon?: string | import('svelte').Snippet,
	 *   iconRight?: string | import('svelte').Snippet,
	 *   loading?: boolean, disabled?: boolean, full?: boolean,
	 *   href?: string, type?: 'button'|'submit'|'reset',
	 *   children?: import('svelte').Snippet, class?: any, [key: string]: any
	 * }}
	 * `href` renders a link styled as a button. `icon` is an Icon name or a snippet.
	 */
	let {
		variant = 'secondary',
		size = 'md',
		icon,
		iconRight,
		loading = false,
		disabled = false,
		full = false,
		href,
		type = 'button',
		children,
		class: className,
		...rest
	} = $props();

	const iconSize = $derived(size === 'lg' ? 18 : size === 'sm' ? 14 : 16);
	const classes = $derived(['btn', variant, size, { full, loading }, className]);
</script>

{#snippet content()}
	{#if loading}
		<Spinner size={iconSize} />
	{:else if typeof icon === 'string'}
		<Icon name={icon} size={iconSize} />
	{:else if icon}
		{@render icon()}
	{/if}
	{#if children}<span class="label">{@render children()}</span>{/if}
	{#if typeof iconRight === 'string'}
		<Icon name={iconRight} size={iconSize} />
	{:else if iconRight}
		{@render iconRight()}
	{/if}
{/snippet}

{#if href && !disabled}
	<a class={classes} {href} aria-busy={loading || undefined} {...rest}>{@render content()}</a>
{:else if href}
	<a class={classes} role="link" aria-disabled="true" {...rest}>{@render content()}</a>
{:else}
	<button class={classes} {type} disabled={disabled || loading} aria-busy={loading || undefined} {...rest}>
		{@render content()}
	</button>
{/if}

<style>
	.btn {
		--btn-bg: transparent;
		--btn-fg: var(--text-1);
		--btn-border: transparent;
		--btn-hover-bg: var(--surface-3);
		position: relative;
		display: inline-flex;
		align-items: center;
		justify-content: center;
		gap: var(--space-2);
		height: var(--control-md);
		padding: 0 var(--space-3);
		border: 1px solid var(--btn-border);
		border-radius: var(--radius);
		background: var(--btn-bg);
		color: var(--btn-fg);
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		line-height: 1;
		white-space: nowrap;
		text-decoration: none;
		user-select: none;
		transition:
			background-color var(--dur-1) var(--ease-out),
			border-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out),
			transform var(--dur-1) var(--ease-out);
	}

	.btn:hover:not(:disabled, [aria-disabled='true']) {
		background: var(--btn-hover-bg);
	}

	.btn:active:not(:disabled, [aria-disabled='true']) {
		transform: translateY(0.5px);
	}

	.btn:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
		border-radius: var(--radius);
	}

	.btn:disabled,
	.btn[aria-disabled='true'] {
		opacity: 0.5;
		cursor: not-allowed;
	}

	.btn.loading {
		cursor: progress;
		opacity: 0.85;
	}

	.label {
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
	}

	/* Sizes */
	.sm {
		height: var(--control-sm);
		padding: 0 var(--space-2);
		gap: var(--space-1);
		font-size: var(--text-sm);
		border-radius: var(--radius-sm);
	}

	.lg {
		height: var(--control-lg);
		padding: 0 var(--space-5);
		font-size: var(--text-md);
	}

	.full {
		width: 100%;
	}

	/* Variants */
	.primary {
		/* off-white with dark text on dark, near-black on light: the accent is not a button color */
		--btn-bg: var(--primary);
		--btn-fg: var(--on-primary);
		--btn-hover-bg: var(--primary-hover);
	}

	.primary:active:not(:disabled) {
		background: var(--primary-press);
	}

	.secondary {
		--btn-bg: var(--surface-2);
		--btn-border: var(--line-strong);
		--btn-hover-bg: var(--surface-3);
	}

	.secondary:hover:not(:disabled, [aria-disabled='true']) {
		border-color: var(--line-hover);
	}

	.ghost {
		--btn-fg: var(--text-2);
		--btn-hover-bg: var(--surface-3);
	}

	.ghost:hover:not(:disabled, [aria-disabled='true']) {
		color: var(--text-1);
	}

	.danger {
		--btn-bg: var(--danger-fill);
		--btn-fg: var(--on-danger);
		--btn-hover-bg: color-mix(in srgb, var(--danger-fill) 88%, white);
	}

	.danger-ghost {
		--btn-fg: var(--danger);
		--btn-hover-bg: var(--danger-soft);
	}
</style>

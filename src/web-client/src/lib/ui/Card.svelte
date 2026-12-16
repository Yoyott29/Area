<script>
	/**
	 * @type {{
	 *   as?: string, href?: string, padding?: 'none'|'sm'|'md'|'lg',
	 *   interactive?: boolean, selected?: boolean, tone?: 'default'|'danger'|'accent',
	 *   title?: string, description?: string, headingLevel?: 2|3|4,
	 *   actions?: import('svelte').Snippet, header?: import('svelte').Snippet,
	 *   children?: import('svelte').Snippet, footer?: import('svelte').Snippet,
	 *   class?: any, [key: string]: any
	 * }}
	 * `href` makes the whole card a link (keep interactive controls out of it).
	 */
	let {
		as = 'div',
		href,
		padding = 'md',
		interactive = false,
		selected = false,
		tone = 'default',
		title,
		description,
		headingLevel = 3,
		actions,
		header,
		children,
		footer,
		class: className,
		...rest
	} = $props();

	const tag = $derived(href ? 'a' : as);
	const classes = $derived([
		'card',
		`pad-${padding}`,
		`tone-${tone}`,
		{ interactive: interactive || href, selected },
		className
	]);
</script>

<svelte:element this={tag} class={classes} {href} {...rest}>
	{#if header}
		{@render header()}
	{:else if title || actions}
		<div class="card-head">
			<div class="card-titles">
				{#if title}<svelte:element this={`h${headingLevel}`} class="card-title">{title}</svelte:element>{/if}
				{#if description}<p class="card-description">{description}</p>{/if}
			</div>
			{#if actions}<div class="card-actions">{@render actions()}</div>{/if}
		</div>
	{/if}
	{@render children?.()}
	{#if footer}<div class="card-foot">{@render footer()}</div>{/if}
</svelte:element>

<style>
	.card {
		position: relative;
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
		min-width: 0;
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
		color: inherit;
		text-decoration: none;
	}

	.pad-none {
		padding: 0;
		gap: 0;
	}

	.pad-sm {
		padding: var(--space-3);
		gap: var(--space-3);
	}

	.pad-md {
		padding: var(--space-5);
	}

	.pad-lg {
		padding: var(--space-8);
		gap: var(--space-5);
	}

	.interactive {
		transition:
			border-color var(--dur-1) var(--ease-out),
			background-color var(--dur-1) var(--ease-out);
	}

	.interactive:hover {
		border-color: var(--line-hover);
		background: var(--surface-2);
	}

	a.card:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
		border-radius: var(--radius-lg);
	}

	.selected {
		border-color: var(--line-hover);
		background: var(--surface-3);
	}

	.tone-danger {
		border-color: var(--danger-line);
		background: color-mix(in srgb, var(--surface-1) 92%, var(--danger));
	}

	.tone-accent {
		border-color: var(--line-hover);
	}

	.card-head {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: var(--space-3);
	}

	.pad-none > .card-head {
		padding: var(--space-4) var(--space-5);
		border-bottom: 1px solid var(--line);
	}

	.card-titles {
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
		min-width: 0;
	}

	.card-title {
		font-size: var(--text-md);
		font-weight: var(--weight-semibold);
		letter-spacing: 0;
	}

	.card-description {
		color: var(--text-2);
		font-size: var(--text-sm);
	}

	.card-actions {
		display: flex;
		align-items: center;
		gap: var(--space-1);
		flex: none;
	}

	.card-foot {
		display: flex;
		align-items: center;
		justify-content: flex-end;
		gap: var(--space-2);
		margin-top: auto;
		padding-top: var(--space-4);
		border-top: 1px solid var(--line);
	}

	.pad-none > .card-foot {
		padding: var(--space-3) var(--space-5);
	}
</style>

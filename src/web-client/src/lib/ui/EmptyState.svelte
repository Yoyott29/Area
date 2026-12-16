<script>
	import Icon from './Icon.svelte';
	import Signal from './Signal.svelte';

	/**
	 * @type {{
	 *   icon?: string, title: string, description?: string, tone?: 'neutral'|'danger',
	 *   size?: 'sm'|'md', bordered?: boolean, signal?: boolean, headingLevel?: 2|3|4,
	 *   action?: import('svelte').Snippet, class?: any
	 * }}
	 * An empty or error area with the signal motif: [icon] ─ ─ ─ ● ─ ─ [ + ].
	 * Write `title` as what is missing and `description` as what to do; put the CTA in `action`.
	 */
	let {
		icon = 'workflow',
		title,
		description,
		tone = 'neutral',
		size = 'md',
		bordered = true,
		signal = true,
		headingLevel = 2,
		action,
		class: className
	} = $props();

	const danger = $derived(tone === 'danger');
</script>

<div class={['empty', size, `tone-${tone}`, { bordered }, className]} role={danger ? 'alert' : undefined}>
	{#if signal}
		<div class="art" aria-hidden="true">
			<span class="tile">
				<Icon name={icon} size={size === 'sm' ? 16 : 18} />
			</span>
			<span class="wire"><Signal tone={danger ? 'muted' : 'accent'} broken={danger} /></span>
			<span class={['tile', 'target', { danger }]}>
				<Icon name={danger ? 'alert-triangle' : 'plus'} size={size === 'sm' ? 14 : 16} />
			</span>
		</div>
	{:else}
		<span class="tile solo" aria-hidden="true"><Icon name={icon} size={18} /></span>
	{/if}
	<div class="text">
		<svelte:element this={`h${headingLevel}`} class="title">{title}</svelte:element>
		{#if description}<p class="description">{description}</p>{/if}
	</div>
	{#if action}<div class="actions">{@render action()}</div>{/if}
</div>

<style>
	.empty {
		position: relative;
		display: flex;
		flex-direction: column;
		align-items: center;
		justify-content: center;
		gap: var(--space-5);
		padding: var(--space-12) var(--space-6);
		text-align: center;
		isolation: isolate;
	}

	.sm {
		gap: var(--space-4);
		padding: var(--space-8) var(--space-5);
	}

	.bordered {
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
	}

	.art {
		display: flex;
		align-items: center;
		gap: 6px;
	}

	.tile {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		width: 40px;
		height: 40px;
		border: 1px solid var(--line-strong);
		border-radius: var(--radius);
		background: var(--surface-2);
		color: var(--text-2);
	}

	.sm .tile {
		width: 32px;
		height: 32px;
	}

	.tile.target {
		border-style: dashed;
		background: transparent;
		box-shadow: none;
		color: var(--text-2);
		border-color: var(--line-hover);
	}

	.tile.target.danger {
		color: var(--danger);
		border-color: var(--danger-line);
		border-style: solid;
		background: var(--danger-soft);
	}

	.wire {
		display: block;
		width: 72px;
	}

	.sm .wire {
		width: 52px;
	}

	.text {
		display: flex;
		flex-direction: column;
		align-items: center;
		gap: var(--space-2);
		max-width: 46ch;
	}

	.title {
		font-size: var(--text-lg);
		font-weight: var(--weight-semibold);
		letter-spacing: var(--tracking-snug);
	}

	.sm .title {
		font-size: var(--text-md);
	}

	.description {
		color: var(--text-2);
		font-size: var(--text-md);
		line-height: var(--leading-relaxed);
	}

	.sm .description {
		font-size: var(--text-sm);
	}

	.actions {
		display: flex;
		flex-wrap: wrap;
		justify-content: center;
		gap: var(--space-2);
	}
</style>

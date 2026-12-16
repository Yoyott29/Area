<script>
	import Icon from './Icon.svelte';

	/**
	 * @type {{
	 *   tone?: 'neutral'|'accent'|'success'|'danger'|'warning'|'info'|'violet'|'then'|'else',
	 *   variant?: 'soft'|'outline'|'solid', size?: 'sm'|'md',
	 *   icon?: string, dot?: boolean, hollow?: boolean, pulse?: boolean, mono?: boolean,
	 *   children?: import('svelte').Snippet, class?: any, [key: string]: any
	 * }}
	 */
	let {
		tone = 'neutral',
		variant = 'soft',
		size = 'md',
		icon,
		dot = false,
		hollow = false,
		pulse = false,
		mono = false,
		children,
		class: className,
		...rest
	} = $props();
</script>

<span class={['badge', tone, variant, size, { mono }, className]} {...rest}>
	{#if dot}<span class={['dot', { pulse, hollow }]} aria-hidden="true"></span>{/if}
	{#if icon}<Icon name={icon} size={size === 'sm' ? 11 : 12} stroke={2} />{/if}
	{@render children?.()}
</span>

<style>
	.badge {
		--tone: var(--text-2);
		--tone-soft: var(--surface-3);
		--tone-line: var(--line-strong);
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
		height: 20px;
		padding: 0 var(--space-2);
		border: 1px solid transparent;
		border-radius: var(--radius-sm);
		background: var(--tone-soft);
		color: var(--tone);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		line-height: 1;
		white-space: nowrap;
		vertical-align: middle;
	}

	.sm {
		height: 16px;
		padding: 0 var(--space-1);
		font-size: var(--text-2xs);
		gap: var(--space-1);
	}

	.mono {
		font-family: var(--font-mono);
		font-size: var(--text-2xs);
		letter-spacing: 0;
	}

	.outline {
		background: transparent;
		border-color: var(--tone-line);
	}

	.solid {
		background: var(--tone);
		color: var(--bg);
	}

	.accent {
		--tone: var(--accent-text);
		--tone-soft: var(--accent-soft);
		--tone-line: var(--accent-line);
	}

	.success {
		--tone: var(--success);
		--tone-soft: var(--success-soft);
		--tone-line: var(--success-line);
	}

	.danger {
		--tone: var(--danger);
		--tone-soft: var(--danger-soft);
		--tone-line: var(--danger-line);
	}

	.warning {
		--tone: var(--warning);
		--tone-soft: var(--warning-soft);
		--tone-line: var(--warning-line);
	}

	.info {
		--tone: var(--info);
		--tone-soft: var(--info-soft);
		--tone-line: var(--info-line);
	}

	.violet {
		--tone: var(--violet);
		--tone-soft: var(--violet-soft);
		--tone-line: var(--violet-line);
	}

	.then {
		--tone: var(--branch-then);
		--tone-soft: var(--branch-then-soft);
		--tone-line: var(--success-line);
	}

	.else {
		--tone: var(--branch-else);
		--tone-soft: var(--branch-else-soft);
		--tone-line: color-mix(in srgb, var(--branch-else) 35%, transparent);
	}

	/* The port: a ringed jack. Filled = connected / live, hollow ring = not connected. */
	.dot {
		position: relative;
		width: 8px;
		height: 8px;
		border-radius: 50%;
		border: 1.5px solid currentColor;
		background: currentColor;
		flex: none;
	}

	.dot.hollow {
		background: transparent;
	}

	.dot.pulse::after {
		content: '';
		position: absolute;
		inset: -3px;
		border-radius: 50%;
		border: 1.5px solid currentColor;
		opacity: 0;
		animation: ping 1.6s var(--ease-out) infinite;
	}

	@keyframes ping {
		0% {
			transform: scale(0.6);
			opacity: 0.8;
		}
		100% {
			transform: scale(1.8);
			opacity: 0;
		}
	}
</style>

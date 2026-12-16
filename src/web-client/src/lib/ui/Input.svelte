<script>
	import Icon from './Icon.svelte';
	import { useField } from './field-context.js';

	/**
	 * @type {{
	 *   value?: any, type?: string, size?: 'sm'|'md'|'lg', icon?: string, mono?: boolean,
	 *   invalid?: boolean, id?: string, element?: HTMLInputElement,
	 *   leading?: import('svelte').Snippet, trailing?: import('svelte').Snippet,
	 *   class?: any, [key: string]: any
	 * }}
	 * Inside a <Field>, id / aria-describedby / aria-invalid / required are wired automatically.
	 */
	let {
		value = $bindable(),
		type = 'text',
		size = 'md',
		icon,
		mono = false,
		invalid = false,
		id,
		element = $bindable(),
		leading,
		trailing,
		class: className,
		...rest
	} = $props();

	const field = useField();
	const isInvalid = $derived(invalid || Boolean(field?.invalid));
</script>

<div class={['ui-control', 'input', size, { mono }, className]} data-invalid={isInvalid}>
	{#if icon}<Icon name={icon} size={size === 'sm' ? 14 : 16} class="input-icon" />{/if}
	{@render leading?.()}
	<input
		bind:this={element}
		bind:value
		{type}
		id={id ?? field?.id}
		aria-describedby={field?.describedBy}
		aria-invalid={isInvalid || undefined}
		required={field?.required || undefined}
		{...rest}
	/>
	{@render trailing?.()}
</div>

<style>
	.input {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		height: var(--control-md);
		padding: 0 var(--space-3);
	}

	.sm {
		height: var(--control-sm);
		padding: 0 var(--space-2);
		font-size: var(--text-sm);
		border-radius: var(--radius-sm);
	}

	.lg {
		height: var(--control-lg);
		padding: 0 var(--space-4);
	}

	input {
		flex: 1;
		min-width: 0;
		height: 100%;
		padding: 0;
		border: 0;
		outline: none;
		background: transparent;
		color: inherit;
	}

	input::-webkit-search-cancel-button {
		display: none;
	}

	.mono input {
		font-family: var(--font-mono);
		font-size: 0.92em;
	}

	.input :global(.input-icon) {
		color: var(--text-3);
	}
</style>

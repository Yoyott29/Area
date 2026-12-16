<script>
	import Icon from './Icon.svelte';
	import { useField } from './field-context.js';

	/**
	 * @type {{
	 *   value?: any, options?: Array<{ value: any, label: string, disabled?: boolean }>,
	 *   placeholder?: string, size?: 'sm'|'md'|'lg', invalid?: boolean, id?: string,
	 *   children?: import('svelte').Snippet, class?: any, [key: string]: any
	 * }}
	 * Native <select> (best keyboard and screen reader support). Pass `options` or <option> children.
	 */
	let {
		value = $bindable(),
		options,
		placeholder,
		size = 'md',
		invalid = false,
		id,
		children,
		class: className,
		...rest
	} = $props();

	const field = useField();
	const isInvalid = $derived(invalid || Boolean(field?.invalid));
</script>

<div class={['ui-control', 'select', size, className]} data-invalid={isInvalid}>
	<select
		bind:value
		id={id ?? field?.id}
		aria-describedby={field?.describedBy}
		aria-invalid={isInvalid || undefined}
		required={field?.required || undefined}
		{...rest}
	>
		{#if placeholder}<option value="" disabled>{placeholder}</option>{/if}
		{#if options}
			{#each options as option (option.value)}
				<option value={option.value} disabled={option.disabled}>{option.label}</option>
			{/each}
		{/if}
		{@render children?.()}
	</select>
	<Icon name="chevrons-up-down" size={14} class="chevron" />
</div>

<style>
	.select {
		position: relative;
		display: flex;
		align-items: center;
		height: var(--control-md);
	}

	select {
		appearance: none;
		width: 100%;
		height: 100%;
		padding: 0 calc(var(--space-3) + 20px) 0 var(--space-3);
		border: 0;
		outline: none;
		background: transparent;
		color: inherit;
		cursor: pointer;
		text-overflow: ellipsis;
	}

	select option {
		background: var(--surface-2);
		color: var(--text-1);
	}

	.sm {
		height: var(--control-sm);
		font-size: var(--text-sm);
		border-radius: var(--radius-sm);
	}

	.sm select {
		padding-left: var(--space-2);
	}

	.lg {
		height: var(--control-lg);
	}

	.select :global(.chevron) {
		position: absolute;
		right: var(--space-2);
		color: var(--text-3);
		pointer-events: none;
	}
</style>

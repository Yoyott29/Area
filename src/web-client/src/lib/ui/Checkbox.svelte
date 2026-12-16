<script>
	import Icon from './Icon.svelte';

	/**
	 * @type {{ checked?: boolean, indeterminate?: boolean, label?: string, description?: string,
	 *   disabled?: boolean, children?: import('svelte').Snippet, class?: any, [key: string]: any }}
	 * Native checkbox (keyboard + forms for free), custom box.
	 */
	let {
		checked = $bindable(false),
		indeterminate = false,
		label,
		description,
		disabled = false,
		children,
		class: className,
		...rest
	} = $props();
</script>

<label class={['checkbox', { disabled }, className]}>
	<span class="box-wrap">
		<input type="checkbox" bind:checked {indeterminate} {disabled} {...rest} />
		<span class="box" aria-hidden="true">
			<Icon name={indeterminate ? 'minus' : 'check'} size={12} stroke={2.5} />
		</span>
	</span>
	{#if label || children || description}
		<span class="text">
			{#if label}<span class="label">{label}</span>{/if}
			{@render children?.()}
			{#if description}<span class="description">{description}</span>{/if}
		</span>
	{/if}
</label>

<style>
	.checkbox {
		display: inline-flex;
		align-items: flex-start;
		gap: var(--space-2);
		cursor: pointer;
		user-select: none;
	}

	.disabled {
		cursor: not-allowed;
		opacity: 0.55;
	}

	.box-wrap {
		position: relative;
		display: inline-flex;
		flex: none;
		margin-top: 1px;
	}

	input {
		position: absolute;
		inset: 0;
		opacity: 0;
		margin: 0;
		cursor: inherit;
	}

	.box {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		width: 16px;
		height: 16px;
		border: 1px solid var(--line-hover);
		border-radius: var(--radius-xs);
		background: var(--surface-2);
		color: transparent;
		transition:
			background-color var(--dur-1) var(--ease-out),
			border-color var(--dur-1) var(--ease-out);
	}

	input:checked + .box,
	input:indeterminate + .box {
		background: var(--primary);
		border-color: var(--primary);
		color: var(--on-primary);
	}

	input:focus-visible + .box {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
	}

	.text {
		display: flex;
		flex-direction: column;
		gap: 2px;
	}

	.label {
		color: var(--text-1);
		font-size: var(--text-md);
		line-height: 1.3;
	}

	.description {
		color: var(--text-3);
		font-size: var(--text-sm);
	}
</style>

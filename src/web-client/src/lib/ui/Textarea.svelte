<script>
	import { useField } from './field-context.js';

	/**
	 * @type {{ value?: string, rows?: number, autosize?: boolean, mono?: boolean, invalid?: boolean, id?: string,
	 *   element?: HTMLTextAreaElement, class?: any, [key: string]: any }}
	 * `autosize` grows with the content (CSS field-sizing where supported).
	 */
	let {
		value = $bindable(''),
		rows = 4,
		autosize = false,
		mono = false,
		invalid = false,
		id,
		element = $bindable(),
		class: className,
		...rest
	} = $props();

	const field = useField();
	const isInvalid = $derived(invalid || Boolean(field?.invalid));
</script>

<textarea
	bind:this={element}
	bind:value
	{rows}
	class={['ui-control', 'textarea', { autosize, mono }, className]}
	id={id ?? field?.id}
	aria-describedby={field?.describedBy}
	aria-invalid={isInvalid || undefined}
	required={field?.required || undefined}
	{...rest}
></textarea>

<style>
	.textarea {
		display: block;
		padding: var(--space-2) var(--space-3);
		line-height: var(--leading-normal);
		resize: vertical;
	}

	.autosize {
		field-sizing: content;
		min-height: calc(var(--control-md) * 2);
		max-height: 24rem;
	}

	.mono {
		font-family: var(--font-mono);
		font-size: var(--text-sm);
	}
</style>

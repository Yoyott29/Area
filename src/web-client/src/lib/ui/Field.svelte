<script>
	import { m } from '#lib/paraglide/messages.js';
	import { setFieldContext } from './field-context.js';

	/**
	 * @type {{
	 *   label?: string, hint?: string, error?: string|string[], required?: boolean, optional?: boolean,
	 *   id?: string, hideLabel?: boolean, labelAside?: import('svelte').Snippet,
	 *   children: import('svelte').Snippet, class?: any
	 * }}
	 * Wraps one control: <Field label="Name" hint="…" error={errors.name}><Input bind:value={name} /></Field>
	 */
	let {
		label,
		hint,
		error,
		required = false,
		optional = false,
		id,
		hideLabel = false,
		labelAside,
		children,
		class: className
	} = $props();

	const uid = $props.id();
	const controlId = $derived(id ?? `field-${uid}`);
	const errorText = $derived(Array.isArray(error) ? error.join(' ') : error);

	setFieldContext({
		get id() {
			return controlId;
		},
		get describedBy() {
			const ids = [];
			if (hint) ids.push(`${controlId}-hint`);
			if (errorText) ids.push(`${controlId}-error`);
			return ids.length ? ids.join(' ') : undefined;
		},
		get invalid() {
			return Boolean(errorText);
		},
		get required() {
			return required;
		}
	});
</script>

<div class={['field', className]}>
	{#if label}
		<div class={['field-label-row', { 'sr-only': hideLabel }]}>
			<label class="field-label" for={controlId}>
				{label}
				{#if optional}<span class="field-optional">({m.common_optional()})</span>{/if}
			</label>
			{#if labelAside}<div class="field-aside">{@render labelAside()}</div>{/if}
		</div>
	{/if}
	{@render children()}
	{#if errorText}
		<p class="field-error" id="{controlId}-error">{errorText}</p>
	{/if}
	{#if hint}
		<p class="field-hint" id="{controlId}-hint">{hint}</p>
	{/if}
</div>

<style>
	.field {
		display: flex;
		flex-direction: column;
		gap: 6px;
		min-width: 0;
	}

	.field-label-row {
		display: flex;
		align-items: baseline;
		justify-content: space-between;
		gap: var(--space-2);
	}

	.field-label {
		color: var(--text-1);
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}

	.field-optional {
		margin-left: 4px;
		color: var(--text-3);
		font-weight: var(--weight-regular);
	}

	.field-aside {
		font-size: var(--text-xs);
		color: var(--text-3);
	}

	.field-hint {
		color: var(--text-3);
		font-size: var(--text-xs);
		line-height: var(--leading-normal);
	}

	.field-error {
		color: var(--danger);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		line-height: var(--leading-normal);
	}
</style>

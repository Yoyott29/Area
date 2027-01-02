<script>
	import { m } from '#lib/paraglide/messages.js';

	let { node, values, fieldPrefix, onchange, errors = {}, references = [] } = $props();

	const properties = $derived(Object.entries(node?.params?.properties ?? {}));
	const required = $derived(new Set(node?.params?.required ?? []));

	function describedBy(fieldId, schema, fieldErrors) {
		const ids = [
			schema.description ? `${fieldId}-help` : '',
			fieldErrors.length ? `${fieldId}-error` : ''
		].filter(Boolean);
		return ids.length ? ids.join(' ') : undefined;
	}

	function parseValue(schema, raw) {
		if (raw === '') return undefined;
		if (schema.type === 'integer' || schema.type === 'number') return Number(raw);
		return raw;
	}

	function update(name, schema, event) {
		const value =
			schema.type === 'boolean'
				? event.currentTarget.checked
				: parseValue(schema, event.currentTarget.value);
		onchange(name, value);
	}

	function updateJson(name, event) {
		const input = event.currentTarget;
		if (input.value.trim() === '') {
			input.setCustomValidity('');
			onchange(name, undefined);
			return;
		}

		try {
			const value = JSON.parse(input.value);
			input.setCustomValidity('');
			onchange(name, value);
		} catch {
			input.setCustomValidity(m.builder_invalid_json());
		}
	}

	function insertReference(name, reference) {
		const current = values[name];
		const next = typeof current === 'string'
			? `${current}${current && !current.endsWith(' ') ? ' ' : ''}${reference}`
			: reference;
		onchange(name, next);
	}
</script>

{#if properties.length === 0}
	<p class="empty-params">{m.builder_no_parameters()}</p>
{:else}
	<div class="parameter-fields">
		{#each properties as [name, schema] (name)}
			{@const fieldId = `${fieldPrefix}-${name}`}
			{@const isRequired = required.has(name)}
			{@const fieldErrors = errors[name] ?? []}
			<div class="parameter-field">
				{#if schema.type === 'boolean'}
					<label class="checkbox-label" for={fieldId}>
						<input
							id={fieldId}
							name={fieldId}
							type="checkbox"
							checked={values[name] ?? schema.default ?? false}
							aria-describedby={describedBy(fieldId, schema, fieldErrors)}
							aria-invalid={fieldErrors.length ? 'true' : undefined}
							onchange={(event) => update(name, schema, event)}
						/>
						<span>{name}{isRequired ? ` (${m.builder_required()})` : ''}</span>
					</label>
				{:else}
					<label for={fieldId}>
						{name}{isRequired ? ` (${m.builder_required()})` : ''}
					</label>
					{#if schema.enum}
						<select
							id={fieldId}
							name={fieldId}
							required={isRequired}
							value={values[name] ?? schema.default ?? ''}
							aria-describedby={describedBy(fieldId, schema, fieldErrors)}
							aria-invalid={fieldErrors.length ? 'true' : undefined}
							onchange={(event) => update(name, schema, event)}
						>
							<option value="">{m.builder_select_parameter()}</option>
							{#each schema.enum as option (option)}
								<option value={option}>{option}</option>
							{/each}
						</select>
					{:else if schema.type === 'object' || schema.type === 'array'}
						<textarea
							id={fieldId}
							name={fieldId}
							rows="4"
							required={isRequired}
							placeholder={schema.type === 'array' ? '[]' : '{}'}
							value={values[name] === undefined ? '' : JSON.stringify(values[name], null, 2)}
							aria-describedby={describedBy(fieldId, schema, fieldErrors)}
							aria-invalid={fieldErrors.length ? 'true' : undefined}
							oninput={(event) => updateJson(name, event)}
						></textarea>
					{:else}
						<input
							id={fieldId}
							name={fieldId}
							type={
								schema.format === 'email'
									? 'email'
									: schema.type === 'integer' || schema.type === 'number'
										? 'number'
										: 'text'
							}
							step={schema.type === 'integer' ? '1' : schema.type === 'number' ? 'any' : undefined}
							min={schema.minimum}
							max={schema.maximum}
							minlength={schema.minLength}
							maxlength={schema.maxLength}
							pattern={schema.pattern}
							required={isRequired}
							value={values[name] ?? schema.default ?? ''}
							aria-describedby={describedBy(fieldId, schema, fieldErrors)}
							aria-invalid={fieldErrors.length ? 'true' : undefined}
							oninput={(event) => update(name, schema, event)}
						/>
					{/if}
				{/if}
				{#if schema.description}
					<p id={`${fieldId}-help`} class="field-help">{schema.description}</p>
				{/if}
				{#if references.length && schema.type === 'string'}
					<div class="reference-picker" aria-label={m.builder_data_mapping_label()}>
						<span>{m.builder_data_mapping_label()}</span>
						{#each references as reference (reference)}
							<button type="button" onclick={() => insertReference(name, reference)}>
								{reference}
							</button>
						{/each}
					</div>
				{/if}
				{#if fieldErrors.length}
					<p id={`${fieldId}-error`} class="field-error">{fieldErrors.join(' ')}</p>
				{/if}
			</div>
		{/each}
	</div>
{/if}

<style>
	.parameter-fields {
		display: grid;
		gap: 1rem;
	}

	.parameter-field {
		display: grid;
		gap: 0.4rem;
	}

	label {
		color: #d8e4de;
		font-weight: 600;
	}

	.checkbox-label {
		display: flex;
		align-items: center;
		gap: 0.65rem;
		min-height: 2.75rem;
	}

	input:not([type='checkbox']),
	select,
	textarea {
		width: 100%;
		min-height: 2.75rem;
		padding: 0.65rem 0.75rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #0d1210;
		color: #f3f7f5;
		font: inherit;
	}

	input[type='checkbox'] {
		width: 1.25rem;
		height: 1.25rem;
		accent-color: #ff8a3d;
	}

	textarea {
		resize: vertical;
		font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
	}

	input:focus-visible,
	select:focus-visible,
	textarea:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.field-error {
		margin: 0;
		color: #ffb2a7;
		font-size: 0.9rem;
		line-height: 1.5;
	}

	.field-help,
	.empty-params {
		margin: 0;
		color: #aab9b1;
		font-size: 0.9rem;
		line-height: 1.5;
	}

	.reference-picker {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 0.4rem;
		color: #aab9b1;
		font-size: 0.82rem;
	}

	.reference-picker button {
		min-height: 2rem;
		padding: 0.35rem 0.55rem;
		border: 1px solid #53675e;
		border-radius: 0.4rem;
		background: #18211d;
		color: #ffb17e;
		font: inherit;
		cursor: pointer;
	}

	.reference-picker button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 2px;
	}
</style>

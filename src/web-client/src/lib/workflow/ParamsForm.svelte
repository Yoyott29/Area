<script>
	import { tick } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { CodeEditor, Field, Input, Select, Switch, Textarea } from '#lib/ui';
	import { humanizeKey } from './model.js';
	import ReferencePicker from './ReferencePicker.svelte';

	/**
	 * @type {{ schema: any, value: Record<string, any>, errors?: Record<string, string[]>,
	 *   upstream?: any[], idPrefix?: string }}
	 * Form generated from a node's JSON schema (`node.params`). `value` is the params object (mutated in place).
	 */
	let { schema, value = $bindable({}), errors = {}, upstream = [], idPrefix = 'pf' } = $props();

	let root = $state();

	const fields = $derived(
		Object.entries(schema?.properties ?? {}).map(([key, prop]) => {
			const type = Array.isArray(prop.type) ? (prop.type.find((t) => t !== 'null') ?? 'string') : (prop.type ?? 'string');
			const required = (schema?.required ?? []).includes(key);
			const kind = prop.enum ? 'enum' : type === 'boolean' ? 'boolean' : type === 'integer' || type === 'number' ? 'number' : prop.format === 'code' ? 'code' : prop.format === 'textarea' ? 'textarea' : prop.format === 'password' ? 'password' : 'text';
			return { key, prop, type, required, kind, label: humanizeKey(key) };
		})
	);

	function set(key, next) {
		if (next === '' || next === undefined || next === null || (typeof next === 'number' && Number.isNaN(next))) delete value[key];
		else value[key] = next;
	}

	function placeholderOf(field) {
		if (field.prop.placeholder) return field.prop.placeholder;
		if (field.prop.default !== undefined && field.prop.default !== null) return String(field.prop.default);
		if (field.prop.format === 'uri') return 'https://';
		return undefined;
	}

	async function insert(key, text) {
		const el = root?.querySelector(`[data-field="${key}"] textarea, [data-field="${key}"] input`);
		const current = String(value[key] ?? '');
		const start = el?.selectionStart ?? current.length;
		const end = el?.selectionEnd ?? current.length;
		set(key, current.slice(0, start) + text + current.slice(end));
		await tick();
		if (el) {
			el.focus();
			const caret = start + text.length;
			el.setSelectionRange(caret, caret);
		}
	}

	const canInsert = (field) => upstream.length > 0 && ['text', 'textarea', 'code'].includes(field.kind);
</script>

<div class="form" bind:this={root}>
	{#each fields as field (field.key)}
		{@const error = errors[field.key]}
		<div class="item" data-field={field.key}>
			{#if field.kind === 'boolean'}
				<Switch checked={!!(value[field.key] ?? field.prop.default)} label={field.label} description={field.prop.description} onchange={(checked) => (value[field.key] = checked)} />
				{#if error?.length}<p class="err" role="alert">{error.join(' ')}</p>{/if}
			{:else}
				<Field label={field.label} hint={field.prop.description} {error} required={field.required}>
					{#snippet labelAside()}
						{#if canInsert(field)}
							<ReferencePicker {upstream} onpick={(text) => insert(field.key, text)} label={m.wf_insert_variable_in({ field: field.label })} />
						{/if}
					{/snippet}
					{#if field.kind === 'enum'}
						<Select
							value={value[field.key] ?? field.prop.default ?? ''}
							options={field.prop.enum.map((v) => ({ value: v, label: String(v) }))}
							placeholder={field.required ? undefined : '—'}
							invalid={!!error?.length}
							onchange={(e) => set(field.key, e.currentTarget.value)}
						/>
					{:else if field.kind === 'number'}
						<Input
							type="number"
							value={value[field.key] ?? ''}
							min={field.prop.minimum}
							max={field.prop.maximum}
							step={field.type === 'integer' ? 1 : 'any'}
							placeholder={placeholderOf(field)}
							invalid={!!error?.length}
							oninput={(e) => set(field.key, e.currentTarget.value === '' ? undefined : e.currentTarget.valueAsNumber)}
						/>
					{:else if field.kind === 'code'}
						<CodeEditor bind:value={() => value[field.key] ?? '', (v) => set(field.key, v)} language="js" rows={7} showHint={false} placeholder={placeholderOf(field)} invalid={!!error?.length} />
					{:else if field.kind === 'textarea'}
						<Textarea rows={3} autosize bind:value={() => value[field.key] ?? '', (v) => set(field.key, v)} placeholder={placeholderOf(field)} invalid={!!error?.length} />
					{:else}
						<Input
							type={field.kind === 'password' ? 'password' : field.prop.format === 'uri' ? 'url' : field.prop.format === 'email' ? 'email' : 'text'}
							value={value[field.key] ?? ''}
							placeholder={placeholderOf(field)}
							maxlength={field.prop.maxLength}
							autocomplete="off"
							invalid={!!error?.length}
							oninput={(e) => set(field.key, e.currentTarget.value)}
						/>
					{/if}
				</Field>
			{/if}
		</div>
	{/each}
	{#if fields.length === 0}
		<p class="none">{m.wf_params_none()}</p>
	{/if}
</div>

<style>
	.form {
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
	}
	.err {
		margin: var(--space-1) 0 0;
		font-size: var(--text-xs);
		color: var(--danger);
	}
	.none {
		margin: 0;
		font-size: var(--text-sm);
		color: var(--text-3);
	}
</style>

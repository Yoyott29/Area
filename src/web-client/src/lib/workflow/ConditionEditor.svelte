<script>
	import { tick } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { Button, CodeEditor, Field, IconButton, Input, Segmented, Select } from '#lib/ui';
	import { newRule, normalizeCondition } from './model.js';
	import ReferencePicker from './ReferencePicker.svelte';

	/**
	 * @type {{ value: any, upstream?: any[], errors?: Array<{key?: string, message: string}> }}
	 * Edits core.condition params in place: rules (match all/any) or a JS expression.
	 */
	let { value = $bindable({}), upstream = [], errors = [] } = $props();

	// Make sure the shape is complete (v1 single rule, empty params…).
	if (!Array.isArray(value.rules) || !value.match || value.expression === undefined) {
		value = normalizeCondition(value);
	}

	let root = $state();
	const operators = $derived(catalog.conditionOperators);
	const modes = $derived([
		{ value: 'rules', label: m.wf_cond_mode_rules(), icon: 'list' },
		{ value: 'code', label: m.wf_cond_mode_code(), icon: 'code' }
	]);
	const matchOptions = $derived([
		{ value: 'all', label: m.wf_cond_match_all() },
		{ value: 'any', label: m.wf_cond_match_any() }
	]);
	const variables = $derived(upstream.flatMap((node) => node.outputs.map((output) => `${node.id}.${output.key}`)));
	const errorFor = (key) => errors.filter((e) => e.key === key).map((e) => e.message);

	function firstReference() {
		const node = upstream.at(-1) ?? upstream[0];
		const output = node?.outputs[0];
		return node && output ? `{{${node.id}.${output.key}}}` : '';
	}

	function addRule() {
		value.rules.push(newRule(value.rules.length ? '' : firstReference(), value.rules.at(-1)?.operator ?? 'equals', ''));
	}

	function isUnary(operator) {
		return operators.find((o) => o.value === operator)?.unary ?? false;
	}

	async function insert(rule, side, text) {
		const el = root?.querySelector(`[data-rule="${value.rules.indexOf(rule)}"][data-side="${side}"] input`);
		const current = String(rule[side] ?? '');
		const start = el?.selectionStart ?? current.length;
		const end = el?.selectionEnd ?? current.length;
		rule[side] = current.slice(0, start) + text + current.slice(end);
		await tick();
		el?.focus();
		el?.setSelectionRange(start + text.length, start + text.length);
	}
</script>

<div class="cond" bind:this={root}>
	<div class="head">
		<Segmented label={m.wf_cond_mode()} options={modes} bind:value={value.mode} size="sm" />
		{#if value.mode !== 'code'}
			<span class="match">
				<span class="muted">{m.wf_cond_when()}</span>
				<Select size="sm" aria-label={m.wf_cond_match()} bind:value={value.match} options={matchOptions} />
				<span class="muted">{m.wf_cond_rules_true()}</span>
			</span>
		{/if}
	</div>

	{#if value.mode === 'code'}
		<Field label={m.wf_cond_expression()} hint={m.wf_cond_expression_hint()} error={errorFor('expression')}>
			<CodeEditor bind:value={value.expression} language="js" rows={3} showHint={false} placeholder="trigger.title.includes('bug')" invalid={errorFor('expression').length > 0} />
		</Field>
		{#if variables.length}
			<div class="vars" aria-label={m.wf_cond_variables()}>
				<span class="muted">{m.wf_cond_variables()}</span>
				{#each variables.slice(0, 14) as variable (variable)}
					<button type="button" class="chip" onclick={() => (value.expression = `${value.expression}${value.expression && !value.expression.endsWith(' ') ? ' ' : ''}${variable}`)}>{variable}</button>
				{/each}
			</div>
		{/if}
	{:else}
		<ul class="rules">
			{#each value.rules as rule, index (rule)}
				{@const leftError = errorFor(`rules.${index}.left`)}
				{@const rightError = errorFor(`rules.${index}.right`)}
				<li class="rule">
					<div class="cell" data-rule={index} data-side="left">
						<Field label={m.wf_cond_left()} hideLabel error={leftError}>
							<Input bind:value={rule.left} mono placeholder={'{{trigger.title}}'} invalid={leftError.length > 0}>
								{#snippet trailing()}
									{#if upstream.length}<ReferencePicker {upstream} onpick={(text) => insert(rule, 'left', text)} label={m.wf_insert_variable_in({ field: m.wf_cond_left() })} />{/if}
								{/snippet}
							</Input>
						</Field>
					</div>
					<div class="op">
						<Select size="md" aria-label={m.wf_cond_operator()} bind:value={rule.operator} options={operators.map((o) => ({ value: o.value, label: o.label }))} />
					</div>
					<div class="cell" data-rule={index} data-side="right">
						{#if !isUnary(rule.operator)}
							<Field label={m.wf_cond_right()} hideLabel error={rightError}>
								<Input bind:value={rule.right} mono placeholder={m.wf_cond_right_placeholder()} invalid={rightError.length > 0}>
									{#snippet trailing()}
										{#if upstream.length}<ReferencePicker {upstream} onpick={(text) => insert(rule, 'right', text)} label={m.wf_insert_variable_in({ field: m.wf_cond_right() })} />{/if}
									{/snippet}
								</Input>
							</Field>
						{/if}
					</div>
					<IconButton icon="x" label={m.wf_cond_remove_rule()} size="sm" onclick={() => value.rules.splice(index, 1)} />
				</li>
			{/each}
		</ul>
		{#if errorFor('rules').length}<p class="err" role="alert">{errorFor('rules').join(' ')}</p>{/if}
		<div><Button variant="ghost" size="sm" icon="plus" onclick={addRule}>{m.wf_cond_add_rule()}</Button></div>
	{/if}
</div>

<style>
	.cond {
		container-type: inline-size;
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
	}
	.head {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.match {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		font-size: var(--text-sm);
	}
	.rules {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
	}
	.rule {
		display: grid;
		grid-template-columns: minmax(0, 1.3fr) minmax(120px, 0.8fr) minmax(0, 1.3fr) auto;
		gap: var(--space-2);
		align-items: start;
	}
	@container (max-width: 560px) {
		.rule {
			grid-template-columns: minmax(0, 1fr) auto;
			padding: var(--space-2);
			border: 1px solid var(--line);
			border-radius: var(--radius);
			background: var(--surface-1);
		}
		.rule > :global(:last-child) {
			grid-column: 2;
			grid-row: 1;
		}
		.rule > :not(:last-child) {
			grid-column: 1;
		}
	}
	.vars {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-1);
		align-items: center;
		font-size: var(--text-xs);
	}
	.chip {
		font-family: var(--font-mono);
		font-size: var(--text-xs);
		padding: 2px var(--space-2);
		border: 1px solid var(--line);
		border-radius: var(--radius-full);
		background: var(--surface-1);
		color: var(--text-2);
		cursor: pointer;
	}
	.chip:hover {
		border-color: var(--line-hover);
		color: var(--text-1);
	}
	.err {
		margin: 0;
		font-size: var(--text-xs);
		color: var(--danger);
	}
	.muted {
		color: var(--text-3);
	}
</style>

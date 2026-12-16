<script>
	import { m } from '#lib/paraglide/messages.js';
	import { normalizeCondition } from '#lib/workflow/model.js';
	import { operatorLabel, UNARY_OPERATORS } from '#lib/state/catalog.svelte.js';
	import NodeShell from '../NodeShell.svelte';
	import { getEditor } from '../editor.svelte.js';

	let { id, selected = false } = $props();
	const ed = getEditor();
	const summary = $derived.by(() => {
		const node = ed.byId.get(id);
		if (!node) return '';
		const p = normalizeCondition(node.params);
		if (p.mode === 'code') return p.expression.split('\n')[0] || m.editor_condition_empty();
		const rule = p.rules[0];
		if (!rule || !rule.left) return m.editor_condition_empty();
		const text = [rule.left, operatorLabel(rule.operator), UNARY_OPERATORS.has(rule.operator) ? '' : rule.right].filter(Boolean).join(' ');
		return p.rules.length > 1 ? `${text} (+${p.rules.length - 1})` : text;
	});
</script>

<NodeShell {id} {selected} kind="condition" branches>
	{#snippet body()}
		<span class="sum" title={summary}>{summary}</span>
	{/snippet}
</NodeShell>

<style>
	.sum {
		display: block;
		font-family: var(--font-mono);
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}
</style>

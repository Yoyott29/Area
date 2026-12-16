<script>
	import { m } from '#lib/paraglide/messages.js';
	import { Icon } from '#lib/ui';
	import NodeShell from '../NodeShell.svelte';
	import { getEditor } from '../editor.svelte.js';

	let { id, selected = false } = $props();
	const ed = getEditor();
	const first = $derived(String(ed.byId.get(id)?.params?.code ?? '').split('\n').find((line) => line.trim()) ?? '');
</script>

<NodeShell {id} {selected} kind="code">
	{#snippet body()}
		<span class="code" title={first}><Icon name="code" size={12} /><span class="line">{first || m.editor_code_empty()}</span></span>
	{/snippet}
</NodeShell>

<style>
	.code {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		color: var(--text-3);
		min-width: 0;
	}
	.line {
		font-family: var(--font-mono);
		color: var(--text-2);
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}
</style>

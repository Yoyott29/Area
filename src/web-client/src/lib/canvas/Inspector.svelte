<script>
	import { m } from '#lib/paraglide/messages.js';
	import { catalog, CONDITION_TYPE } from '#lib/state/catalog.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { Badge, Button, Field, Icon, IconButton, Input, Kbd, ServiceIcon } from '#lib/ui';
	import ConditionEditor from '#lib/workflow/ConditionEditor.svelte';
	import ParamsForm from '#lib/workflow/ParamsForm.svelte';
	import { TRIGGER_ID, referenceText } from '#lib/workflow/model.js';
	import { getEditor, titleOf } from './editor.svelte.js';

	const ed = getEditor();
	const mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);
	const mod = mac ? '⌘' : 'Ctrl';

	const sel = $derived(ed.selected);
	const info = $derived(sel?.type ? catalog.findNode(sel.type) : null);
	const isCondition = $derived(sel?.type === CONDITION_TYPE);
	const errors = $derived(sel ? ed.fieldErrors(sel.id) : {});
	const conditionErrors = $derived(Object.entries(errors).flatMap(([key, messages]) => messages.map((message) => ({ key, message }))));
	const general = $derived(sel ? ed.generalErrors(sel.id) : []);
	const outputs = $derived(sel ? ed.outputsOf(sel.id) : []);
	const description = $derived(isCondition ? m.editor_condition_desc() : (info?.node.description ?? ''));

	async function copy(text) {
		try {
			await navigator.clipboard.writeText(text);
			toast.success(m.common_copied());
		} catch {
			toast.error(m.common_copy_failed());
		}
	}

	const shortcuts = $derived([
		{ keys: [mod, 'S'], label: m.editor_key_save() },
		{ keys: [mod, 'D'], label: m.editor_key_duplicate() },
		{ keys: ['Del'], label: m.editor_key_delete() },
		{ keys: ['F'], label: m.editor_key_fit() },
		{ keys: ['Esc'], label: m.editor_key_deselect() }
	]);
</script>

<aside class="inspector" aria-label={m.editor_inspector()}>
	{#if sel}
		<header>
			<ServiceIcon service={info?.service} size="lg" />
			<div class="titles">
				<h2 class="truncate">{titleOf(sel)}</h2>
				<p class="svc">{info?.service?.display_name ?? ''}</p>
			</div>
			<IconButton icon="x" label={m.editor_deselect()} size="sm" onclick={() => ed.deselect()} />
		</header>
		<div class="scroll">
			{#if description}<p class="desc">{description}</p>{/if}

			{#each general as message (message)}
				<p class="alert" role="alert"><Icon name="alert-triangle" size={14} />{message}</p>
			{/each}

			<Field label={m.editor_node_label()} hint={m.editor_node_label_hint()}>
				<Input bind:value={sel.label} placeholder={titleOf({ ...sel, label: '' })} maxlength="60" />
			</Field>
			<div class="idrow">
				<span class="k">{m.editor_node_id()}</span>
				<code>{sel.id}</code>
				<IconButton icon="copy" label={m.common_copy()} size="sm" onclick={() => copy(sel.id)} />
			</div>

			<div class="sep"></div>

			{#key sel.id}
				{#if isCondition}
					<ConditionEditor bind:value={sel.params} upstream={ed.upstream(sel.id)} errors={conditionErrors} />
				{:else if info}
					<ParamsForm schema={info.node.params} bind:value={sel.params} {errors} upstream={ed.upstream(sel.id)} idPrefix="ins-{sel.id}" />
				{:else}
					<p class="alert" role="alert"><Icon name="alert-triangle" size={14} />{m.editor_node_unknown({ type: sel.type })}</p>
				{/if}
			{/key}

			<div class="sep"></div>
			<section class="outputs" aria-label={m.editor_outputs()}>
				<h3>{m.editor_outputs()}</h3>
				{#if outputs.length}
					<ul>
						{#each outputs as output (output.key)}
							<li>
								<button type="button" class="out" title={output.description || undefined} aria-label={m.editor_copy_reference({ key: output.key })} onclick={() => copy(referenceText(sel.id, output.key))}>
									<code>{output.key}</code>
									<Badge size="sm" mono>{output.type}</Badge>
								</button>
							</li>
						{/each}
					</ul>
					<p class="hint">{m.editor_outputs_hint()}</p>
				{:else}
					<p class="hint">{m.editor_outputs_none()}</p>
				{/if}
			</section>
		</div>
		<footer>
			<Button variant="secondary" size="sm" icon="copy" disabled={sel.id === TRIGGER_ID} onclick={() => ed.duplicate()}>{m.editor_duplicate()}</Button>
			<span class="spacer"></span>
			<Button variant="danger-ghost" size="sm" icon="trash" onclick={() => ed.removeNodes([sel.id])}>{m.common_delete()}</Button>
		</footer>
	{:else if ed.selectedIds.length > 1}
		<div class="scroll center">
			<p class="desc">{m.editor_multi({ count: ed.selectedIds.length })}</p>
			<Button variant="danger" size="sm" icon="trash" onclick={() => ed.deleteSelection()}>{m.common_delete()}</Button>
		</div>
	{:else}
		<header>
			<span class="glyph" aria-hidden="true"><Icon name="workflow" size={18} /></span>
			<div class="titles">
				<h2 class="truncate">{ed.name || m.editor_untitled()}</h2>
				<p class="svc">{m.editor_overview()}</p>
			</div>
		</header>
		<div class="scroll">
			<dl class="stats">
				<div><dt>{m.editor_stat_nodes()}</dt><dd>{ed.nodes.length}</dd></div>
				<div><dt>{m.editor_stat_links()}</dt><dd>{ed.edges.length}</dd></div>
				<div><dt>{m.editor_stat_issues()}</dt><dd class={{ bad: ed.issues.length }}>{ed.issues.length}</dd></div>
			</dl>
			<h3>{m.editor_tips()}</h3>
			<ul class="tips">
				<li>{m.editor_tip_drag()}</li>
				<li>{m.editor_tip_connect()}</li>
				<li>{m.editor_tip_branch()}</li>
				<li>{m.editor_tip_variables()}</li>
			</ul>
			<h3>{m.editor_shortcuts()}</h3>
			<ul class="keys">
				{#each shortcuts as shortcut (shortcut.label)}
					<li><span>{shortcut.label}</span><Kbd keys={shortcut.keys} /></li>
				{/each}
			</ul>
		</div>
	{/if}
</aside>

<style>
	.inspector {
		display: flex;
		flex-direction: column;
		width: 380px;
		min-height: 0;
		border-left: 1px solid var(--line);
		background: var(--surface-1);
	}
	header {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		padding: var(--space-4);
		border-bottom: 1px solid var(--line);
	}
	.glyph {
		display: grid;
		place-items: center;
		width: 40px;
		height: 40px;
		border-radius: var(--radius);
		background: var(--surface-2);
		border: 1px solid var(--line);
		color: var(--text-2);
	}
	.titles {
		flex: 1;
		min-width: 0;
	}
	h2 {
		margin: 0;
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
	}
	.svc {
		margin: 0;
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.scroll {
		flex: 1;
		min-height: 0;
		overflow-y: auto;
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
		padding: var(--space-4);
	}
	.scroll.center {
		align-items: center;
		justify-content: center;
		text-align: center;
	}
	.desc {
		margin: 0;
		font-size: var(--text-sm);
		color: var(--text-2);
	}
	.alert {
		display: flex;
		gap: var(--space-2);
		align-items: flex-start;
		margin: 0;
		padding: var(--space-2) var(--space-3);
		font-size: var(--text-sm);
		color: var(--danger);
		background: var(--danger-soft);
		border: 1px solid var(--danger-line);
		border-radius: var(--radius);
	}
	.idrow {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		margin-top: calc(-1 * var(--space-2));
		font-size: var(--text-xs);
	}
	.k {
		color: var(--text-3);
	}
	code {
		font-family: var(--font-mono);
		font-size: var(--text-xs);
	}
	.sep {
		height: 1px;
		background: var(--line-faint);
		flex: none;
	}
	h3 {
		margin: 0 0 var(--space-2);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-3);
	}
	.outputs ul {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-2);
		list-style: none;
		margin: 0;
		padding: 0;
	}
	.out {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		padding: 2px var(--space-2);
		font: inherit;
		color: var(--text-1);
		background: var(--surface-2);
		border: 1px solid var(--line);
		border-radius: var(--radius-sm);
		cursor: copy;
	}
	.out:hover {
		border-color: var(--line-hover);
	}
	.hint {
		margin: var(--space-2) 0 0;
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	footer {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		padding: var(--space-3) var(--space-4);
		border-top: 1px solid var(--line);
	}
	.stats {
		display: grid;
		grid-template-columns: repeat(3, 1fr);
		gap: var(--space-2);
		margin: 0;
	}
	.stats div {
		padding: var(--space-3);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-2);
	}
	dt {
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	dd {
		margin: 0;
		font-size: var(--text-lg);
		font-weight: var(--weight-medium);
		font-variant-numeric: tabular-nums;
	}
	dd.bad {
		color: var(--warning);
	}
	.tips,
	.keys {
		margin: 0;
		padding: 0;
		list-style: none;
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		font-size: var(--text-sm);
		color: var(--text-2);
	}
	.tips li {
		padding-left: var(--space-4);
		position: relative;
	}
	.tips li::before {
		content: '';
		position: absolute;
		left: 2px;
		top: 0.6em;
		width: 5px;
		height: 5px;
		border-radius: 50%;
		background: var(--text-3);
	}
	.keys li {
		display: flex;
		align-items: center;
		justify-content: space-between;
	}
</style>

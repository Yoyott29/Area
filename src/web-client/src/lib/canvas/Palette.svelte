<script>
	import { m } from '#lib/paraglide/messages.js';
	import { catalog, categoryLabel, CONDITION_TYPE } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { Badge, EmptyState, IconButton, SearchInput, ServiceIcon } from '#lib/ui';
	import { humanize } from '#lib/workflow/model.js';
	import { getEditor } from './editor.svelte.js';

	let { collapsed = $bindable(false) } = $props();

	const ed = getEditor();
	let query = $state('');
	let category = $state('all');

	const needsConnect = (service) => service.auth !== 'none' && !connections.isConnected(service);

	function groupsOf(entries, { logicFirst = false } = {}) {
		const map = new Map();
		for (const { service, node, synthetic } of entries) {
			if (!map.has(service.name)) map.set(service.name, { service, items: [] });
			map.get(service.name).items.push({
				type: node.type,
				title: synthetic ? m.editor_if_else() : humanize(node.type),
				description: synthetic ? m.editor_condition_desc() : node.description,
				service
			});
		}
		return [...map.values()].sort((a, b) => (logicFirst ? Number(b.service.name === 'core') - Number(a.service.name === 'core') : 0) || a.service.display_name.localeCompare(b.service.display_name));
	}

	const triggerGroups = $derived(groupsOf(catalog.triggers()));
	const actionGroups = $derived.by(() => {
		const entries = catalog.reactions();
		const cond = catalog.findNode(CONDITION_TYPE);
		const list = [...entries, { service: cond.service, node: cond.node, synthetic: true }];
		const groups = groupsOf(list, { logicFirst: true });
		// "If / Else" leads the logic group.
		for (const group of groups) group.items.sort((a, b) => Number(b.type === CONDITION_TYPE) - Number(a.type === CONDITION_TYPE));
		return groups;
	});

	const categories = $derived([...new Set([...triggerGroups, ...actionGroups].map((g) => g.service.category))].map((id) => ({ id, label: categoryLabel(id) })));

	function filtered(groups) {
		const q = query.trim().toLowerCase();
		return groups
			.filter((g) => category === 'all' || g.service.category === category)
			.map((g) => ({ ...g, items: q ? g.items.filter((item) => `${g.service.display_name} ${item.title} ${item.description} ${item.type}`.toLowerCase().includes(q)) : g.items }))
			.filter((g) => g.items.length);
	}
	const triggers = $derived(ed.hasTrigger ? [] : filtered(triggerGroups));
	const actions = $derived(filtered(actionGroups));
	const empty = $derived(!triggers.length && !actions.length);

	function dragstart(event, type) {
		event.dataTransfer.setData('application/x-area-node', type);
		event.dataTransfer.effectAllowed = 'copy';
	}
</script>

{#snippet section(label, groups)}
	{#if groups.length}
		<section aria-label={label}>
			<h3>{label}</h3>
			{#each groups as group (group.service.name)}
				<div class="group">
					<div class="ghead">
						<ServiceIcon service={group.service} size="xs" />
						<span class="gname">{group.service.display_name}</span>
						{#if needsConnect(group.service)}
							<Badge tone="warning" size="sm" title={m.wf_picker_not_connected()}>{m.wf_picker_connect()}</Badge>
						{/if}
					</div>
					<ul>
						{#each group.items as item (item.type)}
							<li>
								<button type="button" class="entry" draggable="true" ondragstart={(event) => dragstart(event, item.type)} onclick={() => ed.addNode(item.type)} title={item.description}>
									<span class="etitle">{item.title}</span>
									{#if item.description}<span class="edesc">{item.description}</span>{/if}
								</button>
							</li>
						{/each}
					</ul>
				</div>
			{/each}
		</section>
	{/if}
{/snippet}

<aside class={['palette', { collapsed }]} aria-label={m.editor_palette()}>
	{#if collapsed}
		<IconButton icon="panel-left" label={m.editor_palette_expand()} tooltipPlacement="right" aria-expanded="false" onclick={() => (collapsed = false)} />
	{:else}
		<header>
			<h2>{m.editor_palette()}</h2>
			<IconButton icon="chevron-left" label={m.editor_palette_collapse()} size="sm" aria-expanded="true" onclick={() => (collapsed = true)} />
		</header>
		<div class="tools">
			<SearchInput bind:value={query} size="sm" label={m.wf_picker_search_nodes()} placeholder={m.wf_picker_search_nodes()} />
			<div class="chips" role="group" aria-label={m.wf_picker_categories()}>
				<button type="button" class="chip" aria-pressed={category === 'all'} onclick={() => (category = 'all')}>{m.wf_picker_all()}</button>
				{#each categories as cat (cat.id)}
					<button type="button" class="chip" aria-pressed={category === cat.id} onclick={() => (category = cat.id)}>{cat.label}</button>
				{/each}
			</div>
		</div>
		<div class="scroll" aria-live="polite">
			{#if catalog.status === 'loading' || catalog.status === 'idle'}
				<p class="hint">{m.common_loading()}</p>
			{:else if empty}
				<EmptyState icon="search" size="sm" signal={false} bordered={false} title={m.wf_picker_no_results()} description={m.wf_picker_no_results_hint()} />
			{:else}
				{@render section(m.editor_palette_triggers(), triggers)}
				{@render section(m.editor_palette_actions(), actions)}
			{/if}
		</div>
		<p class="foot">{m.editor_palette_hint()}</p>
	{/if}
</aside>

<style>
	.palette {
		display: flex;
		flex-direction: column;
		width: 280px;
		min-height: 0;
		border-right: 1px solid var(--line);
		background: var(--surface-1);
	}
	.palette.collapsed {
		width: 48px;
		align-items: center;
		padding-top: var(--space-2);
	}
	header {
		display: flex;
		align-items: center;
		justify-content: space-between;
		padding: var(--space-3) var(--space-3) var(--space-2) var(--space-4);
	}
	h2 {
		margin: 0;
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}
	.tools {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		padding: 0 var(--space-3) var(--space-3);
		border-bottom: 1px solid var(--line-faint);
	}
	.chips {
		display: flex;
		gap: var(--space-1);
		overflow-x: auto;
		padding-bottom: 2px;
		scrollbar-width: thin;
	}
	.chip {
		flex: none;
		padding: 0 var(--space-2);
		height: 24px;
		font: inherit;
		font-size: var(--text-xs);
		color: var(--text-2);
		background: transparent;
		border: 1px solid var(--line);
		border-radius: var(--radius-sm);
		cursor: pointer;
	}
	.chip:hover {
		border-color: var(--line-hover);
		color: var(--text-1);
	}
	.chip[aria-pressed='true'] {
		background: var(--surface-3);
		border-color: var(--line-hover);
		color: var(--text-1);
	}
	.scroll {
		flex: 1;
		min-height: 0;
		overflow-y: auto;
		padding: var(--space-2) var(--space-3) var(--space-4);
	}
	h3 {
		margin: var(--space-3) 0 var(--space-1);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-3);
	}
	.group {
		margin-bottom: var(--space-3);
	}
	.ghead {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		padding: var(--space-1) 0;
	}
	.gname {
		flex: 1;
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-2);
	}
	ul {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-direction: column;
		gap: 2px;
	}
	.entry {
		display: flex;
		flex-direction: column;
		width: 100%;
		gap: 1px;
		padding: var(--space-2) var(--space-3);
		text-align: left;
		font: inherit;
		color: var(--text-1);
		background: transparent;
		border: 1px solid transparent;
		border-radius: var(--radius);
		cursor: grab;
	}
	.entry:hover {
		background: var(--surface-2);
		border-color: var(--line);
	}
	.entry:active {
		cursor: grabbing;
	}
	.etitle {
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}
	.edesc {
		font-size: var(--text-xs);
		color: var(--text-3);
		display: -webkit-box;
		-webkit-line-clamp: 2;
		line-clamp: 2;
		-webkit-box-orient: vertical;
		overflow: hidden;
	}
	.hint,
	.foot {
		margin: 0;
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.foot {
		padding: var(--space-2) var(--space-4);
		border-top: 1px solid var(--line-faint);
	}
</style>

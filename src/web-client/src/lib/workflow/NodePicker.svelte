<script>
	import { tick } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { href } from '#lib/nav.js';
	import { catalog, categoryLabel } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { Badge, Button, EmptyState, Icon, Modal, SearchInput, ServiceIcon } from '#lib/ui';
	import { humanize } from './model.js';

	/**
	 * @type {{ open?: boolean, kind?: 'trigger'|'action', onpick: (type: string) => void, title?: string }}
	 * Modal to pick a trigger or an action node: search, category chips, services, then nodes.
	 */
	let { open = $bindable(false), kind = 'action', onpick, title } = $props();

	let query = $state('');
	let category = $state('all');
	let serviceName = $state(null);
	let search = $state();

	$effect(() => {
		if (!open) return;
		query = '';
		category = 'all';
		serviceName = null;
		catalog.load();
		connections.load();
		tick().then(() => tick()).then(() => search?.focus());
	});

	const entries = $derived(kind === 'trigger' ? catalog.triggers() : catalog.reactions());
	const groups = $derived.by(() => {
		const map = new Map();
		for (const entry of entries) {
			if (!map.has(entry.service.name)) map.set(entry.service.name, { service: entry.service, nodes: [] });
			map.get(entry.service.name).nodes.push(entry.node);
		}
		const list = [...map.values()].sort((a, b) => a.service.display_name.localeCompare(b.service.display_name));
		if (kind === 'action') list.sort((a, b) => Number(b.service.name === 'core') - Number(a.service.name === 'core'));
		return list;
	});
	const categories = $derived([...new Set(groups.map((g) => g.service.category))].map((id) => ({ id, label: categoryLabel(id) })));
	const visibleGroups = $derived(groups.filter((g) => category === 'all' || g.service.category === category));
	const current = $derived(groups.find((g) => g.service.name === serviceName) ?? null);

	const results = $derived.by(() => {
		const q = query.trim().toLowerCase();
		if (!q) return [];
		return visibleGroups
			.flatMap((g) => g.nodes.map((node) => ({ service: g.service, node })))
			.filter(({ service, node }) => `${service.display_name} ${humanize(node.type)} ${node.description} ${node.type}`.toLowerCase().includes(q))
			.slice(0, 40);
	});

	const needsConnect = (service) => service.auth !== 'none' && !connections.isConnected(service);

	function pick(type) {
		onpick(type);
		open = false;
	}
</script>

<Modal bind:open title={title ?? (kind === 'trigger' ? m.wf_picker_trigger_title() : m.wf_picker_action_title())} description={kind === 'trigger' ? m.wf_picker_trigger_desc() : m.wf_picker_action_desc()} size="lg">
	<div class="picker">
		<SearchInput bind:value={query} bind:element={search} label={m.wf_picker_search_nodes()} placeholder={m.wf_picker_search_nodes()} />
		{#if !query}
			<div class="chips" role="group" aria-label={m.wf_picker_categories()}>
				<button type="button" class="chip" aria-pressed={category === 'all'} onclick={() => ((category = 'all'), (serviceName = null))}>{m.wf_picker_all()}</button>
				{#each categories as cat (cat.id)}
					<button type="button" class="chip" aria-pressed={category === cat.id} onclick={() => ((category = cat.id), (serviceName = null))}>{cat.label}</button>
				{/each}
			</div>
		{/if}

		<div class="scroll" aria-live="polite">
			{#if catalog.status === 'loading'}
				<p class="muted">{m.common_loading()}</p>
			{:else if query}
				{#if results.length === 0}
					<EmptyState icon="search" size="sm" signal={false} bordered={false} title={m.wf_picker_no_results()} description={m.wf_picker_no_results_hint()} />
				{:else}
					<ul class="nodes">
						{#each results as { service, node } (node.type)}
							<li>
								<button type="button" class="node" onclick={() => pick(node.type)}>
									<ServiceIcon {service} size="md" />
									<span class="txt">
										<span class="t">{humanize(node.type)} <span class="svc">· {service.display_name}</span></span>
										<span class="d">{node.description}</span>
									</span>
									{#if needsConnect(service)}<Badge tone="warning" size="sm" icon="plug">{m.wf_picker_connect()}</Badge>{/if}
								</button>
							</li>
						{/each}
					</ul>
				{/if}
			{:else if current}
				<div class="crumb">
					<Button variant="ghost" size="sm" icon="chevron-left" onclick={() => (serviceName = null)}>{m.common_back()}</Button>
					<ServiceIcon service={current.service} size="sm" />
					<strong>{current.service.display_name}</strong>
					{#if needsConnect(current.service)}
						<span class="spacer"></span>
						<Badge tone="warning" icon="plug">{m.wf_picker_not_connected()}</Badge>
						<a class="link" href={href('/services')}>{m.wf_picker_connect_link()}</a>
					{/if}
				</div>
				<ul class="nodes">
					{#each current.nodes as node (node.type)}
						<li>
							<button type="button" class="node" onclick={() => pick(node.type)}>
								<span class="txt">
									<span class="t">{humanize(node.type)}</span>
									<span class="d">{node.description}</span>
								</span>
								<Icon name="plus" size={16} />
							</button>
						</li>
					{/each}
				</ul>
			{:else if visibleGroups.length === 0}
				<EmptyState icon="plug" size="sm" signal={false} bordered={false} title={m.wf_picker_no_results()} />
			{:else}
				<ul class="grid">
					{#each visibleGroups as group (group.service.name)}
						<li>
							<button type="button" class="tile" onclick={() => (serviceName = group.service.name)}>
								<ServiceIcon service={group.service} size="lg" />
								<span class="name">{group.service.display_name}</span>
								<span class="count">{m.wf_picker_count({ count: group.nodes.length })}</span>
								{#if needsConnect(group.service)}
									<span class="warn" title={m.wf_picker_not_connected()}><Icon name="plug" size={12} /><span class="sr-only">{m.wf_picker_not_connected()}</span></span>
								{/if}
							</button>
						</li>
					{/each}
				</ul>
			{/if}
		</div>
	</div>
</Modal>

<style>
	.picker {
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
		min-height: 360px;
	}
	.chips {
		display: flex;
		gap: var(--space-1);
		flex-wrap: wrap;
	}
	.chip {
		padding: 3px var(--space-3);
		font: inherit;
		font-size: var(--text-xs);
		border: 1px solid var(--line);
		border-radius: var(--radius-full);
		background: transparent;
		color: var(--text-2);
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
		overflow-y: auto;
		max-height: min(52vh, 460px);
		margin-inline: calc(var(--space-1) * -1);
		padding: var(--space-1);
	}
	ul {
		list-style: none;
		margin: 0;
		padding: 0;
	}
	.grid {
		display: grid;
		grid-template-columns: repeat(auto-fill, minmax(128px, 1fr));
		gap: var(--space-2);
	}
	.tile {
		position: relative;
		width: 100%;
		display: flex;
		flex-direction: column;
		align-items: flex-start;
		gap: var(--space-2);
		padding: var(--space-3);
		font: inherit;
		text-align: left;
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		color: var(--text-1);
		cursor: pointer;
		transition: border-color var(--dur-fast) var(--ease-out), background var(--dur-fast) var(--ease-out);
	}
	.tile:hover {
		border-color: var(--line-hover);
		background: var(--surface-2);
	}
	.name {
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}
	.count {
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.warn {
		position: absolute;
		top: var(--space-2);
		right: var(--space-2);
		color: var(--warning);
	}
	.nodes {
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
	}
	.node {
		width: 100%;
		display: flex;
		align-items: center;
		gap: var(--space-3);
		padding: var(--space-3);
		font: inherit;
		text-align: left;
		background: transparent;
		border: 1px solid transparent;
		border-radius: var(--radius-md);
		color: var(--text-3);
		cursor: pointer;
	}
	.node:hover {
		background: var(--surface-2);
		border-color: var(--line);
		color: var(--text-1);
	}
	.txt {
		flex: 1;
		min-width: 0;
		display: flex;
		flex-direction: column;
		gap: 2px;
	}
	.t {
		color: var(--text-1);
		font-weight: var(--weight-medium);
		font-size: var(--text-sm);
	}
	.svc {
		color: var(--text-3);
		font-weight: var(--weight-regular, 400);
	}
	.d {
		font-size: var(--text-xs);
		color: var(--text-2);
		display: -webkit-box;
		-webkit-line-clamp: 2;
		line-clamp: 2;
		-webkit-box-orient: vertical;
		overflow: hidden;
	}
	.crumb {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		margin-bottom: var(--space-2);
		flex-wrap: wrap;
	}
	.link {
		font-size: var(--text-sm);
		color: var(--accent-text);
	}
	.muted {
		color: var(--text-3);
		font-size: var(--text-sm);
	}
</style>

<script>
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import { Drawer, EmptyState, ErrorState, PageMeta, SearchInput, Segmented, Select, Skeleton, Button } from '#lib/ui';
	import { catalog, categoryLabel } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { formatNumber } from '#lib/format.js';
	import ServiceCard from './ServiceCard.svelte';
	import ServiceDrawer from './ServiceDrawer.svelte';
	import { connectionState } from './helpers.js';

	let query = $state('');
	let category = $state('all');
	let sort = $state('name');
	let view = $state('grid');

	onMount(() => {
		catalog.load();
		connections.load();
		const refresh = () => {
			if (document.visibilityState === 'visible') connections.load({ force: true });
		};
		document.addEventListener('visibilitychange', refresh);
		window.addEventListener('focus', refresh);
		return () => {
			document.removeEventListener('visibilitychange', refresh);
			window.removeEventListener('focus', refresh);
		};
	});

	const services = $derived(catalog.services);
	const totals = $derived({
		triggers: services.reduce((sum, service) => sum + service.actions.length, 0),
		reactions: services.reduce((sum, service) => sum + service.reactions.length, 0)
	});

	const normalize = (text) =>
		String(text ?? '')
			.toLowerCase()
			.normalize('NFD')
			.replace(/\p{Diacritic}/gu, '');

	/** Search index per service: name, description, node names and descriptions. */
	const index = $derived(
		new Map(
			services.map((service) => [
				service.name,
				normalize(
					[
						service.display_name,
						service.name,
						service.description,
						...[...service.actions, ...service.reactions].flatMap((node) => [node.name.replaceAll('_', ' '), node.description])
					].join(' ')
				)
			])
		)
	);

	const connectedCount = $derived(services.filter((service) => service.auth !== 'none' && connections.isConnected(service)).length);

	const visible = $derived.by(() => {
		const terms = normalize(query).split(/\s+/).filter(Boolean);
		const list = services.filter((service) => {
			if (category === 'connected' && !(service.auth !== 'none' && connections.get(service))) return false;
			if (category !== 'all' && category !== 'connected' && service.category !== category) return false;
			const text = index.get(service.name) ?? '';
			return terms.every((term) => text.includes(term));
		});
		const byName = (a, b) => a.display_name.localeCompare(b.display_name);
		if (sort === 'nodes') return list.toSorted((a, b) => b.actions.length + b.reactions.length - (a.actions.length + a.reactions.length) || byName(a, b));
		if (sort === 'category') {
			const order = catalog.categories.map((entry) => entry.id);
			return list.toSorted((a, b) => order.indexOf(a.category) - order.indexOf(b.category) || byName(a, b));
		}
		return list.toSorted(byName);
	});

	const chips = $derived([
		{ id: 'all', label: m.services_filter_all(), count: services.length },
		{ id: 'connected', label: m.services_filter_connected(), count: connectedCount },
		...catalog.categories.map((entry) => ({ id: entry.id, label: entry.label, count: entry.services.length }))
	]);

	const filtering = $derived(query.trim() !== '' || category !== 'all');

	function clear() {
		query = '';
		category = 'all';
	}

	// Drawer state lives in the URL (?service=id)
	const selectedId = $derived(page.url.searchParams.get('service'));
	const selected = $derived(selectedId ? catalog.service(selectedId) : null);

	function setSelected(open) {
		if (open) return;
		const url = new URL(page.url);
		url.searchParams.delete('service');
		goto(url, { noScroll: true, keepFocus: true });
	}
</script>

<PageMeta title={m.services_title()} />

<div class="page">
	{#if catalog.status === 'error'}
		<ErrorState error={catalog.error} onretry={() => catalog.load({ force: true })} retrying={false} />
	{:else}
		<header class="head">
			{#if catalog.ready}
				<p class="stats tabular">
					<span>{m.services_stat_services({ count: formatNumber(services.length) })}</span>
					<span>{m.services_stat_triggers({ count: formatNumber(totals.triggers) })}</span>
					<span>{m.services_stat_reactions({ count: formatNumber(totals.reactions) })}</span>
				</p>
			{:else}
				<Skeleton width="260px" height="20px" />
			{/if}

			<div class="toolbar">
				<div class="search">
					<SearchInput bind:value={query} shortcut="/" label={m.services_search_label()} placeholder={m.services_search_placeholder()} />
				</div>
				<div class="sort"><Select
					bind:value={sort}
					aria-label={m.services_sort_label()}
					options={[
						{ value: 'name', label: m.services_sort_name() },
						{ value: 'nodes', label: m.services_sort_nodes() },
						{ value: 'category', label: m.services_sort_category() }
					]}
				/></div>
				<Segmented
					bind:value={view}
					label={m.services_view_label()}
					iconOnly
					options={[
						{ value: 'grid', label: m.services_view_grid(), icon: 'grid' },
						{ value: 'list', label: m.services_view_list(), icon: 'list' }
					]}
				/>
			</div>

			<div class="chips" role="group" aria-label={m.services_filter_label()}>
				{#if catalog.ready}
					{#each chips as chip (chip.id)}
						<button type="button" class="chip" aria-pressed={category === chip.id} onclick={() => (category = chip.id)}>
							{chip.label}<span class="n tabular">{chip.count}</span>
						</button>
					{/each}
				{:else}
					{#each [64, 96, 88, 110, 80] as width (width)}<Skeleton {width} height="28px" />{/each}
				{/if}
			</div>
		</header>

		<p class="sr-only" role="status" aria-live="polite">{catalog.ready ? m.services_results({ count: visible.length }) : ''}</p>

		{#if !catalog.ready}
			<div class="grid" aria-busy="true">
				{#each Array.from({ length: 9 }, (_, i) => i) as n (n)}
					<div class="skel">
						<Skeleton width="40px" height="40px" />
						<Skeleton lines={2} />
						<Skeleton width="60%" height="20px" />
					</div>
				{/each}
			</div>
		{:else if services.length === 0}
			<EmptyState icon="plug" title={m.services_empty_catalog_title()} description={m.services_empty_catalog_text()}>
				{#snippet action()}<Button variant="secondary" icon="refresh" onclick={() => catalog.load({ force: true })}>{m.common_retry()}</Button>{/snippet}
			</EmptyState>
		{:else if visible.length === 0}
			{#if category === 'connected' && query.trim() === ''}
				<EmptyState icon="link" title={m.services_empty_connected_title()} description={m.services_empty_connected_text()}>
					{#snippet action()}<Button variant="secondary" onclick={clear}>{m.services_filter_all()}</Button>{/snippet}
				</EmptyState>
			{:else}
				<EmptyState icon="search" title={m.services_empty_title()} description={m.services_empty_text()}>
					{#snippet action()}<Button variant="secondary" onclick={clear}>{m.services_empty_clear()}</Button>{/snippet}
				</EmptyState>
			{/if}
		{:else}
			<ul class={['grid', view]}>
				{#each visible as service (service.name)}
					<li class="cell"><ServiceCard {service} {view} state={connectionState(connections, service)} /></li>
				{/each}
			</ul>
		{/if}
	{/if}
</div>

<Drawer open={Boolean(selected)} title={selected?.display_name ?? ''} width="520px" onclose={() => setSelected(false)}>
	{#if selected}
		{#key selected.name}<ServiceDrawer service={selected} />{/key}
	{/if}
</Drawer>

<style>
	.page {
		gap: var(--space-5);
	}

	.head {
		display: grid;
		gap: var(--space-4);
	}

	.stats {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-4);
		margin: 0;
		color: var(--text-3);
		font-family: var(--font-mono);
		font-size: var(--text-xs);
	}

	.toolbar {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: var(--space-3);
	}

	.sort {
		flex: 0 0 170px;
	}
	.search {
		flex: 1 1 280px;
		max-width: 480px;
	}

	.chips {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-2);
	}

	@media (max-width: 760px) {
		.chips {
			flex-wrap: nowrap;
			overflow-x: auto;
			padding-bottom: var(--space-1);
			scrollbar-width: thin;
		}

		.chip {
			flex: none;
		}
	}

	.chip {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		height: 28px;
		padding: 0 var(--space-3);
		border: 1px solid var(--line);
		border-radius: var(--radius-md);
		background: transparent;
		color: var(--text-2);
		font-size: var(--text-sm);
		transition:
			background-color var(--dur-1) var(--ease-out),
			border-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out);
	}

	.chip:hover {
		border-color: var(--line-hover);
		color: var(--text-1);
	}

	.chip[aria-pressed='true'] {
		border-color: var(--line-hover);
		background: var(--surface-3);
		color: var(--text-1);
	}

	.chip:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 1px;
	}

	.n {
		color: var(--text-3);
		font-family: var(--font-mono);
		font-size: var(--text-xs);
	}

	.grid {
		display: grid;
		grid-template-columns: repeat(auto-fill, minmax(280px, 1fr));
		gap: var(--space-3);
		list-style: none;
		padding: 0;
		margin: 0;
	}

	.grid.list {
		grid-template-columns: 1fr;
		gap: var(--space-2);
	}

	.cell {
		display: grid;
		min-width: 0;
	}

	.skel {
		display: grid;
		gap: var(--space-3);
		padding: var(--space-4);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
	}

	@media (prefers-reduced-motion: no-preference) {
		.cell {
			animation: rise var(--dur-3) var(--ease-out) backwards;
		}

		@keyframes rise {
			from {
				opacity: 0;
				transform: translateY(4px);
			}
		}
	}
</style>

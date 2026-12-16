<script>
	import { m } from '#lib/paraglide/messages.js';
	import { Icon, ServiceIcon } from '#lib/ui';
	import { categoryLabel } from '#lib/state/catalog.svelte.js';
	import { authLabel } from './helpers.js';

	/** @type {{ service: any, state: 'none'|'connected'|'reconnect'|'disconnected', view: 'grid'|'list' }} */
	let { service, state, view } = $props();

	const link = $derived(`?service=${encodeURIComponent(service.name)}`);
</script>

<article class={['card', view, state]}>
	<div class="icon"><ServiceIcon {service} size="lg" /></div>

	<div class="main">
		<div class="titles">
			<h3><a href={link} data-sveltekit-noscroll class="stretch">{service.display_name}</a></h3>
			<span class="category">{categoryLabel(service.category)}</span>
		</div>
		<p class="desc">{service.description}</p>
	</div>

	<div class="foot">
		<p class="status">
			{#if state === 'connected'}
				<span class="port on" aria-hidden="true"></span><span class="st">{m.services_status_connected()}</span>
			{:else if state === 'reconnect'}
				<span class="port warn" aria-hidden="true"></span><span class="st warn">{m.services_status_reconnect()}</span>
			{:else if state === 'disconnected'}
				<span class="port" aria-hidden="true"></span><span class="st">{m.services_status_disconnected()}</span>
			{/if}
			<span class="auth">{authLabel(service.auth)}</span>
		</p>

		<p class="counts mono" aria-label="{m.services_card_triggers({ count: service.actions.length })}, {m.services_card_reactions({ count: service.reactions.length })}">
			<span title={m.services_card_triggers({ count: service.actions.length })}><Icon name="zap" size={12} />{service.actions.length}</span>
			<span title={m.services_card_reactions({ count: service.reactions.length })}><Icon name="play" size={12} />{service.reactions.length}</span>
		</p>
	</div>
</article>

<style>
	.card {
		position: relative;
		display: grid;
		grid-template-columns: auto minmax(0, 1fr);
		grid-template-areas:
			'icon main'
			'foot foot';
		align-content: start;
		gap: var(--space-3) var(--space-3);
		padding: var(--space-4);
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
		transition:
			border-color var(--dur-2) var(--ease-out),
			background-color var(--dur-2) var(--ease-out);
	}

	.card:hover,
	.card:focus-within {
		border-color: var(--line-hover);
		background: var(--surface-2);
	}

	.icon { grid-area: icon; }
	.main { grid-area: main; min-width: 0; }
	.foot { grid-area: foot; }

	.list {
		grid-template-columns: auto minmax(0, 1fr) auto;
		grid-template-areas: 'icon main foot';
		align-items: center;
		padding: var(--space-3) var(--space-4);
		border-radius: var(--radius-md);
	}

	.foot {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: var(--space-4);
		padding-top: var(--space-3);
		border-top: 1px solid var(--line);
	}

	.list .foot {
		padding-top: 0;
		border-top: 0;
		min-width: 280px;
	}

	.titles {
		display: flex;
		align-items: baseline;
		gap: var(--space-2);
		min-width: 0;
	}

	h3 {
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		min-width: 0;
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	h3 a {
		color: var(--text-1);
		text-decoration: none;
	}

	/* the whole card is the link target */
	.stretch::after {
		content: '';
		position: absolute;
		inset: 0;
		z-index: 1;
	}

	.stretch:focus-visible {
		outline: none;
	}

	.card:has(.stretch:focus-visible) {
		outline: 2px solid var(--focus-ring);
		outline-offset: 1px;
	}

	.category {
		color: var(--text-3);
		font-size: var(--text-xs);
		white-space: nowrap;
	}

	.desc {
		margin-top: var(--space-1);
		color: var(--text-2);
		font-size: var(--text-sm);
		line-height: var(--leading-snug);
		display: -webkit-box;
		-webkit-line-clamp: 2;
		line-clamp: 2;
		-webkit-box-orient: vertical;
		overflow: hidden;
		min-height: calc(2 * 1.4em);
	}

	.list .desc {
		-webkit-line-clamp: 1;
		line-clamp: 1;
		min-height: 0;
	}

	.status {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		min-width: 0;
		margin: 0;
		color: var(--text-3);
		font-size: var(--text-xs);
		white-space: nowrap;
	}

	.st {
		color: var(--text-2);
	}

	.st.warn {
		color: var(--warning);
	}

	.auth {
		overflow: hidden;
		text-overflow: ellipsis;
	}

	.st + .auth::before {
		content: '/';
		margin-right: var(--space-2);
		color: var(--line-strong);
	}

	/* the port: filled = connected, ring = not connected */
	.port {
		flex: none;
		width: 8px;
		height: 8px;
		box-sizing: border-box;
		border: 1.5px solid var(--text-3);
		border-radius: 50%;
	}

	.port.on {
		border-color: var(--text-1);
		background: var(--text-1);
	}

	.port.warn {
		border-color: var(--warning);
	}

	.counts {
		display: flex;
		flex: none;
		gap: var(--space-3);
		margin: 0;
		color: var(--text-3);
		font-size: var(--text-xs);
		font-variant-numeric: tabular-nums;
	}

	.counts span {
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
	}

	@media (max-width: 760px) {
		.list {
			grid-template-columns: auto minmax(0, 1fr);
			grid-template-areas:
				'icon main'
				'foot foot';
		}

		.list .foot {
			min-width: 0;
			padding-top: var(--space-3);
			border-top: 1px solid var(--line);
		}
	}

	@media (prefers-reduced-motion: reduce) {
		.card {
			transition: none;
		}
	}
</style>

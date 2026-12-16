<script>
	import { m } from '#lib/paraglide/messages.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { Icon, ServiceIcon } from '#lib/ui';
	import { humanize } from './model.js';

	/**
	 * @type {{ type: string, label?: string, tone?: 'trigger'|'then'|'else'|'logic'|'default',
	 *   status?: 'valid'|'invalid'|'idle', open?: boolean, collapsible?: boolean, kind?: string,
	 *   actions?: import('svelte').Snippet, children?: import('svelte').Snippet, id?: string }}
	 * Compact card of a configured node: icon, service, title, validity dot, optional body.
	 */
	let { type, label, tone = 'default', status = 'idle', open = $bindable(true), collapsible = false, kind, actions, children, id } = $props();

	const info = $derived(type ? catalog.findNode(type) : null);
	const title = $derived(label || (type ? humanize(type) : m.wf_node_choose()));
	const statusText = $derived(status === 'valid' ? m.wf_status_valid() : status === 'invalid' ? m.wf_status_invalid() : '');
</script>

<article class={['node', `tone-${tone}`, { invalid: status === 'invalid' }]} {id}>
	<header>
		<ServiceIcon service={info?.service} name={info?.service?.display_name} size="md" />
		<div class="titles">
			<span class="svc">{kind ?? info?.service?.display_name ?? ''}{#if kind && info?.service} · {info.service.display_name}{/if}</span>
			<h4>{title}</h4>
		</div>
		{#if status !== 'idle'}
			<span class={['dot', status]} title={statusText}><span class="sr-only">{statusText}</span></span>
		{/if}
		<div class="actions">{@render actions?.()}</div>
		{#if collapsible}
			<button type="button" class="toggle" aria-expanded={open} aria-label={open ? m.wf_node_collapse() : m.wf_node_expand()} onclick={() => (open = !open)}>
				<Icon name="chevron-down" size={16} />
			</button>
		{/if}
	</header>
	{#if children && open}
		<div class="body">{@render children()}</div>
	{/if}
</article>

<style>
	.node {
		--tone: var(--line-strong);
		position: relative;
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		transition: border-color var(--dur-1) var(--ease-out);
	}
	.node::before {
		content: '';
		position: absolute;
		left: -1px;
		top: var(--space-3);
		bottom: var(--space-3);
		width: 2px;
		border-radius: 0 2px 2px 0;
		background: var(--tone);
	}
	.tone-trigger {
		--tone: var(--node-trigger);
	}
	.tone-then {
		--tone: var(--branch-then);
	}
	.tone-else {
		--tone: var(--branch-else);
	}
	.tone-logic {
		--tone: var(--text-3);
	}
	.invalid {
		border-color: var(--danger-line);
	}
	header {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		padding: var(--space-3) var(--space-3) var(--space-3) var(--space-4);
	}
	.titles {
		min-width: 0;
		flex: 1;
	}
	.svc {
		display: block;
		font-size: var(--text-xs);
		color: var(--text-3);
		white-space: nowrap;
		overflow: hidden;
		text-overflow: ellipsis;
	}
	h4 {
		margin: 0;
		font-size: var(--text-base);
		font-weight: var(--weight-medium);
		color: var(--text-1);
		white-space: nowrap;
		overflow: hidden;
		text-overflow: ellipsis;
	}
	.dot {
		width: 8px;
		height: 8px;
		border-radius: var(--radius-full);
		flex: none;
	}
	.dot.valid {
		background: var(--success);
	}
	.dot.invalid {
		background: var(--danger);
	}
	.actions {
		display: flex;
		align-items: center;
		gap: var(--space-1);
	}
	.toggle {
		display: inline-grid;
		place-items: center;
		width: var(--control-sm);
		height: var(--control-sm);
		border: 0;
		border-radius: var(--radius-sm);
		background: none;
		color: var(--text-3);
		cursor: pointer;
	}
	.toggle:hover {
		background: var(--surface-3);
		color: var(--text-1);
	}
	.toggle[aria-expanded='true'] :global(svg) {
		transform: rotate(180deg);
	}
	.body {
		padding: var(--space-1) var(--space-4) var(--space-4) var(--space-4);
		border-top: 1px solid var(--line-faint);
		padding-top: var(--space-4);
	}
</style>

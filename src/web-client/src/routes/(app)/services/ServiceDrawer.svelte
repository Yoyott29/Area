<script>
	import { m } from '#lib/paraglide/messages.js';
	import { Button, Field, Icon, Input, Modal, ServiceIcon } from '#lib/ui';
	import { ApiError, errorMessage } from '#lib/api/client.js';
	import { formatDateTime } from '#lib/format.js';
	import { href } from '#lib/nav.js';
	import { catalog, categoryLabel } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { authLabel, humanize, paramCount } from './helpers.js';

	/** @type {{ service: any }} */
	let { service } = $props();

	const connection = $derived(connections.get(service));
	const reconnect = $derived(connections.needsReconnect(service));
	const shared = $derived(service.connection_service && service.connection_service !== service.name ? catalog.service(service.connection_service) : null);
	const isForm = $derived(service.auth === 'api_key' || service.auth === 'webhook_url');
	const fields = $derived(
		service.credential_fields.length
			? service.credential_fields
			: [{ key: 'value', label: authLabel(service.auth), secret: true, placeholder: null }]
	);

	let values = $state({});
	let account = $state('');
	let saving = $state(false);
	let formError = $state('');
	let fieldErrors = $state.raw({});
	let starting = $state(false);
	let confirmOpen = $state(false);
	let disconnecting = $state(false);
	let editing = $state(false);

	const showForm = $derived(isForm && (!connection || reconnect || editing));

	function fieldError(key) {
		const errors = fieldErrors;
		const hit = Object.keys(errors).find((path) => path.toLowerCase() === `credentials.${key}`.toLowerCase());
		return hit ? errors[hit].join(' ') : undefined;
	}

	async function save(event) {
		event.preventDefault();
		formError = '';
		fieldErrors = {};
		saving = true;
		try {
			const credentials = Object.fromEntries(fields.map((field) => [field.key, (values[field.key] ?? '').trim()]));
			await connections.saveCredentials(service.name, credentials, account.trim() || undefined);
			toast.success(m.services_cred_saved({ service: service.display_name }));
			values = {};
			account = '';
			editing = false;
		} catch (error) {
			if (error instanceof ApiError && error.isValidation) {
				fieldErrors = error.fieldErrors;
				const known = new Set(fields.map((field) => `credentials.${field.key}`.toLowerCase()));
				const rest = Object.entries(error.fieldErrors).filter(([path]) => !known.has(path.toLowerCase()));
				if (rest.length) formError = rest.map(([, messages]) => messages.join(' ')).join(' ');
			} else {
				formError = errorMessage(error);
			}
		} finally {
			saving = false;
		}
	}

	async function connectOAuth() {
		starting = true;
		formError = '';
		try {
			await connections.startOAuth(service.name);
		} catch (error) {
			formError = errorMessage(error);
			starting = false;
		}
	}

	async function disconnect() {
		disconnecting = true;
		try {
			await connections.disconnect(service.name);
			toast.success(m.services_disconnected_toast({ service: service.display_name }));
			confirmOpen = false;
		} catch (error) {
			toast.error(m.services_disconnect_error(), { description: errorMessage(error) });
		} finally {
			disconnecting = false;
		}
	}

	const first = $derived(service.actions[0] ? `trigger=${service.actions[0].type}` : service.reactions[0] ? `action=${service.reactions[0].type}` : '');
	const useHref = $derived(href('/workflows/new') + (first ? `?${first}` : ''));
</script>

<div class="drawer-content stack" style:--brand={service.color ?? 'var(--accent)'}>
	<header class="hero">
		<ServiceIcon {service} size="xl" />
		<div class="hero-text">
			<p class="meta">{categoryLabel(service.category)} / {authLabel(service.auth)}</p>
			<p class="muted">{service.description}</p>
		</div>
	</header>

	<section class="block" aria-labelledby="conn-title">
		<h3 id="conn-title" class="block-title">{m.services_drawer_connection()}</h3>

		{#if service.auth === 'none'}
			<div class="panel stack">
				<div class="row">
					<strong>{m.services_none_title()}</strong>
				</div>
				<p class="muted small">{m.services_none_text()}</p>
				<Button variant="primary" icon="plus" href={useHref}>{m.services_use_in_workflow()}</Button>
			</div>
		{:else}
			<div class="panel stack">
				{#if shared}
					<p class="muted small">{m.services_shared_connection({ service: shared.display_name })}</p>
				{/if}

				{#if connection}
					<div class="connected">
						<div class="row">
							{#if reconnect}
								<span class="port warn" aria-hidden="true"></span><span class="small">{m.services_status_reconnect()}</span>
							{:else}
								<span class="port on" aria-hidden="true"></span><span class="small">{m.services_connected_state()}</span>
							{/if}
						</div>
						<dl>
							{#if connection.externalAccount}
								<div>
									<dt>{m.services_connected_account()}</dt>
									<dd class="mono truncate">{connection.externalAccount}</dd>
								</div>
							{/if}
							<div>
								<dd class="muted small">{m.services_connected_since({ date: formatDateTime(connection.createdAt) })}</dd>
							</div>
						</dl>
						{#if reconnect}<p class="muted small" role="status">{m.services_reconnect_state()}</p>{/if}
					</div>
				{/if}

				{#if service.auth === 'oauth2'}
					{#if service.connectable === false}
						<p class="note"><Icon name="info" size={14} />{m.services_oauth_unavailable()}</p>
					{:else}
						{#if !connection || reconnect}
							<p class="muted small">{m.services_oauth_hint({ service: service.display_name })}</p>
							<Button variant="primary" icon="link" loading={starting} onclick={connectOAuth}>
								{reconnect ? m.services_oauth_reconnect({ service: service.display_name }) : m.services_oauth_connect({ service: service.display_name })}
							</Button>
						{/if}
					{/if}
				{:else if showForm}
					<form class="stack" onsubmit={save} novalidate>
						{#if service.auth_help || service.auth_help_url}
							<p class="muted small">
								{service.auth_help ?? ''}
								{#if service.auth_help_url}
									<a href={service.auth_help_url} target="_blank" rel="noopener noreferrer" class="ext">
										{m.services_cred_help_link()}<Icon name="external-link" size={12} />
									</a>
								{/if}
							</p>
						{/if}
						{#each fields as field (field.key)}
							<Field label={field.label} error={fieldError(field.key)} hint={field.secret ? m.services_cred_secret_hint() : undefined} required>
								<Input
									type={field.secret === false ? 'text' : 'password'}
									placeholder={field.placeholder ?? ''}
									autocomplete="off"
									spellcheck="false"
									mono
									bind:value={values[field.key]}
								/>
							</Field>
						{/each}
						<Field label={m.services_cred_account()} hint={m.services_cred_account_hint()} optional>
							<Input autocomplete="off" bind:value={account} />
						</Field>
						{#if formError}<p class="error" role="alert">{formError}</p>{/if}
						<div class="row">
							<Button type="submit" variant="primary" icon="key" loading={saving}>{m.services_cred_save()}</Button>
							{#if editing}<Button variant="ghost" onclick={() => (editing = false)}>{m.common_cancel()}</Button>{/if}
						</div>
					</form>
				{:else if isForm && connection}
					<div class="row">
						<Button variant="secondary" icon="pencil" onclick={() => (editing = true)}>{m.services_cred_replace()}</Button>
						<Button variant="danger-ghost" icon="unlink" onclick={() => (confirmOpen = true)}>{m.services_disconnect()}</Button>
					</div>
				{/if}

				{#if service.auth === 'oauth2' && formError}<p class="error" role="alert">{formError}</p>{/if}

				{#if connection && !(isForm && !showForm)}
					<div class="row">
						<Button variant="danger-ghost" icon="unlink" onclick={() => (confirmOpen = true)}>{m.services_disconnect()}</Button>
					</div>
				{/if}
			</div>
		{/if}
	</section>

	{#each [{ id: 'triggers', title: m.services_drawer_triggers(), nodes: service.actions, icon: 'zap' }, { id: 'reactions', title: m.services_drawer_reactions(), nodes: service.reactions, icon: 'play' }] as group (group.id)}
		<section class="block" aria-labelledby="{group.id}-title">
			<h3 id="{group.id}-title" class="block-title">
				{group.title} <span class="count tabular">{group.nodes.length}</span>
			</h3>
			{#if group.nodes.length === 0}
				<p class="muted small">{m.services_drawer_no_nodes()}</p>
			{:else}
				<ul class="nodes">
					{#each group.nodes as node (node.type)}
						<li class="node">
							<div class="node-head">
								<Icon name={group.icon} size={14} />
								<strong>{humanize(node.name)}</strong>
								<span class="spacer"></span>
								<span class="subtle small">{m.services_node_params({ count: paramCount(node) })}</span>
							</div>
							{#if node.description}<p class="muted small">{node.description}</p>{/if}
							{#if node.outputs.length}
								<ul class="outputs" aria-label={m.services_node_outputs()}>
									{#each node.outputs as output (output.key)}
										<li class="mono" title={output.description}>{output.key}</li>
									{/each}
								</ul>
							{/if}
						</li>
					{/each}
				</ul>
			{/if}
		</section>
	{/each}
</div>

<Modal bind:open={confirmOpen} title={m.services_disconnect_title({ service: service.display_name })} description={m.services_disconnect_text({ service: service.display_name })} size="sm">
	{#snippet footer()}
		<Button variant="ghost" onclick={() => (confirmOpen = false)}>{m.common_cancel()}</Button>
		<Button variant="danger" loading={disconnecting} onclick={disconnect}>{m.services_disconnect_confirm()}</Button>
	{/snippet}
</Modal>

<style>
	.drawer-content {
		--stack-gap: var(--space-6);
	}

	.hero {
		display: flex;
		gap: var(--space-4);
		align-items: flex-start;
		padding-bottom: var(--space-5);
		border-bottom: 1px solid var(--line);
		position: relative;
	}

	.hero-text {
		display: grid;
		gap: var(--space-2);
		min-width: 0;
	}

	.meta {
		margin: 0;
		color: var(--text-3);
		font-size: var(--text-xs);
	}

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

	.small {
		font-size: var(--text-sm);
	}

	.block {
		display: grid;
		gap: var(--space-3);
	}

	.block-title {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		color: var(--text-1);
	}

	.count {
		padding: 0 6px;
		border-radius: var(--radius-sm);
		background: var(--surface-3);
		color: var(--text-3);
		font-family: var(--font-mono);
	}

	.panel {
		--stack-gap: var(--space-3);
		padding: var(--space-4);
		border: 1px solid var(--line);
		border-radius: var(--radius-md);
		background: var(--surface-2);
	}

	.connected {
		display: grid;
		gap: var(--space-2);
	}

	dl {
		display: grid;
		gap: var(--space-1);
		margin: 0;
	}

	dt {
		color: var(--text-3);
		font-size: var(--text-xs);
	}

	dd {
		margin: 0;
		font-size: var(--text-sm);
	}

	.note {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		color: var(--text-3);
		font-size: var(--text-sm);
	}

	.error {
		color: var(--danger);
		font-size: var(--text-sm);
	}

	.ext {
		display: inline-flex;
		align-items: center;
		gap: 3px;
		color: inherit;
		text-decoration: underline;
		text-underline-offset: 2px;
	}

	.nodes {
		display: grid;
		gap: var(--space-2);
		list-style: none;
		padding: 0;
		margin: 0;
	}

	.node {
		display: grid;
		gap: var(--space-1);
		padding: var(--space-3);
		border: 1px solid var(--line);
		border-radius: var(--radius-md);
		background: var(--surface-1);
	}

	.node-head {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		color: var(--text-1);
		font-size: var(--text-sm);
	}

	.outputs {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-1);
		list-style: none;
		padding: 0;
		margin: var(--space-1) 0 0;
	}

	.outputs li {
		padding: 1px 6px;
		border: 1px solid var(--line);
		border-radius: var(--radius-xs);
		background: var(--surface-2);
		color: var(--text-2);
		font-size: var(--text-xs);
	}
</style>

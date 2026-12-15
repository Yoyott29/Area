<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { getAccessToken } from '#lib/api/auth.js';
	import {
		ConnectionsApiError,
		loadConnectionStatuses,
		loadServiceCatalog,
		startOAuthConnection
	} from '#lib/api/connections.js';
	import { describeConnection } from '#lib/oauth/connection-status.js';
	import AppHeader from '#lib/components/AppHeader.svelte';

	let catalogState = $state('loading');
	let services = $state([]);
	let catalogError = $state('');
	let signedIn = $state(false);
	let connectingService = $state('');
	let connectErrors = $state({});
	let startedServices = $state({});
	let authorizationLinks = $state({});
	let connections = $state({});
	let connectionsState = $state('idle');
	let catalogRequest;
	let connectionsRequest;

	onMount(() => {
		signedIn = Boolean(getAccessToken());
		loadCatalog();
		loadConnections();
		return () => {
			catalogRequest?.abort();
			connectionsRequest?.abort();
		};
	});

	// The consent page opens in another tab: coming back to this one is when a new connection shows up.
	function loadConnections() {
		if (!signedIn) return;
		connectionsRequest?.abort();
		const controller = new AbortController();
		connectionsRequest = controller;
		connectionsState = 'loading';

		loadConnectionStatuses(controller.signal)
			.then((result) => {
				connections = result;
				connectionsState = 'ready';
			})
			.catch((error) => {
				if (controller.signal.aborted) return;
				console.error('Unable to load the connection statuses', error);
				if (error instanceof ConnectionsApiError && error.status === 401) signedIn = false;
				connectionsState = 'failed';
			});
	}

	function connectionMessage(connection) {
		const kind = describeConnection(connection);
		if (kind === 'user_grant') {
			return m.services_status_user_grant({ account: connection.account ?? '' });
		}
		if (kind === 'needs_reconnect') return m.services_status_needs_reconnect();
		if (kind === 'deployment_token') return m.services_status_deployment_token();
		return m.services_status_not_connected();
	}

	function loadCatalog() {
		catalogRequest?.abort();
		const controller = new AbortController();
		catalogRequest = controller;
		catalogState = 'loading';
		catalogError = '';

		loadServiceCatalog(controller.signal)
			.then((result) => {
				services = result;
				catalogState = result.length ? 'ready' : 'empty';
			})
			.catch((error) => {
				if (controller.signal.aborted) return;
				console.error('Unable to load the service catalog', error);
				catalogError = getErrorMessage(error);
				catalogState = 'failed';
			});
	}

	function getErrorMessage(error) {
		if (error instanceof ConnectionsApiError) {
			if (error.kind === 'configuration') return m.services_api_config_error();
			if (error.kind === 'network') return m.services_network_error();
			if (error.kind === 'invalid_catalog') return m.services_bad_catalog();
			if (error.kind === 'invalid_response') return m.services_invalid_response();
			if (error.kind === 'auth_required' || error.status === 401) {
				signedIn = false;
				return m.services_sign_in_required();
			}
			if (
				error.status === 404 &&
				error.body &&
				typeof error.body === 'object' &&
				error.body.code === 'service_not_connectable'
			) {
				return m.services_not_connectable();
			}
			if (error.kind === 'http') {
				return m.services_server_error({ status: error.status });
			}
		}

		return m.services_unexpected_error();
	}

	async function connect(service) {
		if (!signedIn || !getAccessToken()) {
			signedIn = false;
			connectErrors[service.name] = m.services_sign_in_required();
			return;
		}

		connectErrors[service.name] = '';
		delete authorizationLinks[service.name];
		delete startedServices[service.name];
		connectingService = service.name;

		const popup = window.open('about:blank', '_blank');
		if (popup) popup.opener = null;

		try {
			const { authorizationUrl } = await startOAuthConnection(service.name);
			startedServices[service.name] = true;

			let opened = false;
			try {
				if (popup && !popup.closed) {
					popup.location.replace(authorizationUrl);
					opened = true;
				}
			} catch {
				opened = false;
			}

			if (!opened) authorizationLinks[service.name] = authorizationUrl;
		} catch (error) {
			popup?.close();
			console.error(`Unable to start OAuth for ${service.name}`, error);
			connectErrors[service.name] = getErrorMessage(error);
		} finally {
			connectingService = '';
		}
	}
</script>

<svelte:head>
	<title>{m.services_title()} — AREA</title>
</svelte:head>

<svelte:window onfocus={loadConnections} />

<AppHeader />

<main>
	<header class="page-heading">
		<p class="eyebrow">{m.services_eyebrow()}</p>
		<h1>{m.services_title()}</h1>
		<p class="intro">{m.services_description()}</p>
	</header>

	<p class="notice" role="note">{m.services_api_note()}</p>

	{#if !signedIn}
		<p class="auth-notice" role="note">
			{m.services_sign_in_required()}
			<a href="/login">{m.services_sign_in()}</a>
		</p>
	{/if}

	<section class="service-section" aria-label={m.services_title()}>
		{#if catalogState === 'loading'}
			<p role="status" aria-live="polite">{m.services_loading()}</p>
		{:else if catalogState === 'failed'}
			<p class="error" role="alert">{catalogError}</p>
			<button class="secondary-button" type="button" onclick={loadCatalog}>
				{m.services_retry()}
			</button>
		{:else if catalogState === 'empty'}
			<p role="status">{m.services_empty()}</p>
		{:else}
			<div class="service-grid">
				{#each services as service (service.name)}
					<article class="service-card">
						<div class="card-heading">
							<div>
								<h2>{service.display_name}</h2>
								<p class="service-id">{service.name}</p>
							</div>
							<span class="auth-kind">
								{#if service.auth === 'oauth2'}
									{m.services_oauth_label()}
								{:else if service.auth === 'webhook_url'}
									{m.services_webhook_label()}
								{:else if service.auth === 'none'}
									{m.services_no_auth_label()}
								{:else}
									{m.services_unknown_auth({ auth: service.auth })}
								{/if}
							</span>
						</div>

						<p class="service-counts">
							{m.api_service_counts({
								actions: service.actions.length,
								reactions: service.reactions.length
							})}
						</p>

						{#if service.auth === 'oauth2'}
							{#if connections[service.name]}
								<p class="connection-status" role="status">
									{connectionMessage(connections[service.name])}
								</p>
							{:else if connectionsState === 'loading'}
								<p class="connection-status" role="status">{m.services_status_loading()}</p>
							{:else if connectionsState === 'failed'}
								<p class="connection-status" role="status">{m.services_status_unknown()}</p>
							{/if}
							{#if connections[service.name]?.connectable === false}
								<p class="muted">{m.services_not_connectable()}</p>
							{/if}
							<button
								class="connect-button"
								type="button"
								aria-label={m.services_connect_action({ service: service.display_name })}
								disabled={!signedIn ||
									connectingService === service.name ||
									connections[service.name]?.connectable === false}
								aria-busy={connectingService === service.name}
								onclick={() => connect(service)}
							>
								{connectingService === service.name
									? m.services_connecting()
									: m.services_connect()}
							</button>
							{#if startedServices[service.name]}
								<p class="success" role="status" aria-live="polite">
									{m.services_authorization_started()}
								</p>
							{/if}
							{#if authorizationLinks[service.name]}
								<a
									class="fallback-link"
									href={authorizationLinks[service.name]}
									target="_blank"
									rel="noopener noreferrer"
									aria-label={m.services_open_authorization_action({
										service: service.display_name
									})}
								>
									{m.services_open_authorization()}
								</a>
							{/if}
							{#if connectErrors[service.name]}
								<p class="error" role="alert">{connectErrors[service.name]}</p>
								{#if !signedIn}
									<a class="fallback-link" href="/login">{m.services_sign_in()}</a>
								{/if}
							{/if}
						{:else if service.auth === 'webhook_url'}
							<p class="muted">{m.services_webhook_unavailable()}</p>
						{:else if service.auth === 'none'}
							<p class="muted">{m.services_no_auth_needed()}</p>
						{:else}
							<p class="muted">{m.services_unknown_auth({ auth: service.auth })}</p>
						{/if}
					</article>
				{/each}
			</div>
		{/if}
	</section>
</main>

<style>
	main {
		width: min(100% - 2rem, 72rem);
		margin-inline: auto;
		padding-block: clamp(2.5rem, 8vw, 5rem);
	}

	.page-heading {
		max-width: 48rem;
		margin-bottom: 2rem;
	}

	.eyebrow {
		margin: 0 0 0.75rem;
		color: #ff8a3d;
		font-family: var(--font-display);
		font-size: 0.8rem;
		letter-spacing: 0.16em;
		text-transform: uppercase;
	}

	h1,
	h2 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		line-height: 1.2;
	}

	h1 {
		font-size: clamp(2rem, 6vw, 3.5rem);
	}

	h2 {
		font-size: 1.25rem;
	}

	.intro {
		max-width: 60ch;
		margin: 1rem 0 0;
		color: #aab9b1;
		line-height: 1.7;
	}

	.notice,
	.auth-notice {
		margin: 0 0 1rem;
		padding: 0.9rem 1rem;
		border-left: 3px solid #ffb17e;
		background: #18211d;
		color: #d8e4de;
		line-height: 1.6;
	}

	.auth-notice a,
	.fallback-link {
		color: #ffb17e;
		font-weight: 700;
	}

	.auth-notice a {
		margin-left: 0.4rem;
	}

	.service-section {
		margin-top: 2rem;
	}

	.service-grid {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(min(100%, 19rem), 1fr));
		gap: 1rem;
	}

	.service-card {
		display: grid;
		align-content: start;
		gap: 1rem;
		padding: 1.25rem;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	.card-heading {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: 0.75rem;
	}

	.service-id,
	.service-counts,
	.connection-status,
	.muted {
		margin: 0;
		color: #aab9b1;
		font-size: 0.9rem;
	}

	.service-id {
		margin-top: 0.35rem;
		font-family: var(--font-display);
	}

	.auth-kind {
		flex: 0 0 auto;
		padding: 0.3rem 0.55rem;
		border: 1px solid #53675e;
		border-radius: 999px;
		color: #d8e4de;
		font-size: 0.75rem;
	}

	.connection-status {
		padding: 0.65rem 0.75rem;
		border-radius: 0.4rem;
		background: #18211d;
	}

	.connect-button,
	.secondary-button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #ff8a3d;
		border-radius: 0.5rem;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.connect-button {
		background: #ff8a3d;
		color: #0d1210;
	}

	.secondary-button {
		background: #18211d;
		color: #d8e4de;
	}

	.connect-button:disabled,
	.secondary-button:disabled {
		cursor: not-allowed;
		opacity: 0.6;
	}

	button:focus-visible,
	a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.success {
		margin: 0;
		color: #9de0b5;
		line-height: 1.5;
	}

	.error {
		margin: 0;
		color: #ff9a8b;
		line-height: 1.5;
		overflow-wrap: anywhere;
	}
</style>

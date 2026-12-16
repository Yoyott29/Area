import { deleteConnection, listConnections, saveConnection, startConnection } from '#lib/api/connections.js';
import { catalog } from './catalog.svelte.js';

/**
 * The user's connected accounts (GET /connections), loaded on demand and kept in sync
 * by saveCredentials / disconnect. Services with `connection_service` share the connection
 * of that service (google_* → gmail).
 */
class Connections {
	/** [{ serviceId, externalAccount, status: 'active'|'needs_reconnect', createdAt }] */
	items = $state.raw([]);
	/** 'idle' | 'loading' | 'ready' | 'error' */
	status = $state('idle');
	error = $state.raw(null);

	#promise = null;
	#byService = $derived(new Map(this.items.map((item) => [item.serviceId, item])));

	load({ force = false } = {}) {
		if (this.#promise && !force) return this.#promise;
		if (this.status === 'ready' && !force) return Promise.resolve(this);
		this.status = 'loading';
		this.error = null;
		this.#promise = listConnections()
			.then((items) => {
				this.items = items;
				this.status = 'ready';
			})
			.catch((error) => {
				this.error = error;
				this.status = 'error';
			})
			.then(() => {
				this.#promise = null;
				return this;
			});
		return this.#promise;
	}

	/** The service id whose connection a service uses. */
	connectionId(serviceOrId) {
		const service = typeof serviceOrId === 'string' ? catalog.service(serviceOrId) : serviceOrId;
		if (!service) return typeof serviceOrId === 'string' ? serviceOrId : null;
		return service.connection_service || service.name;
	}

	/** The stored connection used by a service (honoring connection_service), or null. */
	get(serviceOrId) {
		return this.#byService.get(this.connectionId(serviceOrId)) ?? null;
	}

	/** True when the service needs no account or has an active connection. */
	isConnected(serviceOrId) {
		const service = typeof serviceOrId === 'string' ? catalog.service(serviceOrId) : serviceOrId;
		if (service?.auth === 'none') return true;
		return this.get(serviceOrId)?.status === 'active';
	}

	needsReconnect(serviceOrId) {
		return this.get(serviceOrId)?.status === 'needs_reconnect';
	}

	/**
	 * Starts an OAuth2 connection: asks the API for the provider URL and opens it.
	 * Default: navigates this tab. `{ newTab: true }` opens a new tab instead (refresh with load({ force: true }) when the user comes back).
	 * Throws ApiError (e.g. 404 code 'service_not_connectable').
	 */
	async startOAuth(serviceId, { newTab = false } = {}) {
		const target = this.connectionId(serviceId);
		const { authorizationUrl } = await startConnection(target);
		if (newTab) window.open(authorizationUrl, '_blank', 'noopener');
		else window.location.assign(authorizationUrl);
		return authorizationUrl;
	}

	/** Connects an api_key / webhook_url service. Throws ApiError (400 → fieldErrors). */
	async saveCredentials(serviceId, credentials, account) {
		const target = this.connectionId(serviceId);
		const saved = await saveConnection(target, credentials, account);
		const row = {
			serviceId: target,
			externalAccount: saved?.externalAccount ?? account ?? '',
			status: saved?.status ?? 'active',
			createdAt: new Date().toISOString()
		};
		this.items = [...this.items.filter((item) => item.serviceId !== target), row];
		return saved;
	}

	async disconnect(serviceId) {
		const target = this.connectionId(serviceId);
		await deleteConnection(target);
		this.items = this.items.filter((item) => item.serviceId !== target);
	}
}

export const connections = new Connections();

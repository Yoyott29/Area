import { PUBLIC_API_URL } from '$app/env/public';
import { clearAccessToken, getAccessToken } from './auth.js';
import { readResponseBody } from './response-body.js';
import { validateOAuthAuthorizationUrl } from '#lib/oauth/authorization-url.js';
import { parseConnectionStatuses } from '#lib/oauth/connection-status.js';

export class ConnectionsApiError extends Error {
	constructor(kind, { cause, status, body } = {}) {
		super(`Connections API request failed (${kind})`, { cause });
		this.name = 'ConnectionsApiError';
		this.kind = kind;
		this.status = status;
		this.body = body;
	}
}

async function request(path, { signal, authenticated = false } = {}) {
	if (!PUBLIC_API_URL) {
		throw new ConnectionsApiError('configuration');
	}

	const headers = new Headers();
	const accessToken = authenticated ? getAccessToken() : null;
	if (authenticated && !accessToken) {
		throw new ConnectionsApiError('auth_required', { status: 401 });
	}
	if (accessToken) {
		headers.set('Authorization', `Bearer ${accessToken}`);
	}

	let response;
	try {
		response = await fetch(`${PUBLIC_API_URL.replace(/\/+$/, '')}${path}`, {
			headers,
			signal
		});
	} catch (error) {
		if (error instanceof Error && error.name === 'AbortError') throw error;
		throw new ConnectionsApiError('network', { cause: error });
	}

	let body;
	try {
		body = await readResponseBody(response);
	} catch (error) {
		throw new ConnectionsApiError('invalid_response', {
			cause: error,
			status: response.status
		});
	}

	if (!response.ok) {
		if (response.status === 401 && authenticated) clearAccessToken();
		throw new ConnectionsApiError('http', {
			status: response.status,
			body
		});
	}

	return { body, response };
}

export async function loadServiceCatalog(signal) {
	const { body } = await request('/about.json', { signal });
	if (
		!Array.isArray(body?.server?.services) ||
		body.server.services.some(
			(service) =>
				!service ||
				typeof service.name !== 'string' ||
				typeof service.display_name !== 'string' ||
				typeof service.auth !== 'string' ||
				!Array.isArray(service.actions) ||
				!Array.isArray(service.reactions)
		)
	) {
		throw new ConnectionsApiError('invalid_catalog');
	}

	return body.server.services;
}

export async function loadConnectionStatuses(signal) {
	const { body, response } = await request('/connections', { signal, authenticated: true });

	try {
		return parseConnectionStatuses(body);
	} catch (error) {
		throw new ConnectionsApiError('invalid_response', {
			cause: error,
			status: response.status
		});
	}
}

export async function startOAuthConnection(serviceId) {
	const { body, response } = await request(
		`/connections/${encodeURIComponent(serviceId)}/start`,
		{ authenticated: true }
	);

	if (
		!body ||
		typeof body.authorizationUrl !== 'string' ||
		typeof body.expiresAt !== 'string' ||
		!Number.isFinite(Date.parse(body.expiresAt))
	) {
		throw new ConnectionsApiError('invalid_response', { status: response.status });
	}

	try {
		return {
			authorizationUrl: validateOAuthAuthorizationUrl(body.authorizationUrl),
			expiresAt: new Date(body.expiresAt)
		};
	} catch (error) {
		throw new ConnectionsApiError('invalid_response', {
			cause: error,
			status: response.status
		});
	}
}

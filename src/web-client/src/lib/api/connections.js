import { validateOAuthAuthorizationUrl } from '#lib/oauth/authorization-url.js';
import { api, ApiError, expect } from './client.js';

const path = (serviceId) => `/connections/${encodeURIComponent(serviceId)}`;

/** GET /connections → [{ serviceId, externalAccount, status: 'active'|'needs_reconnect', createdAt }] */
export async function listConnections(signal) {
	const body = await api('/connections', { signal });
	expect(Array.isArray(body) && body.every((row) => row && typeof row.serviceId === 'string'));
	return body;
}

/** GET /connections/{id}/start → { authorizationUrl (validated https/local), expiresAt: Date } */
export async function startConnection(serviceId) {
	const body = await api(`${path(serviceId)}/start`);
	expect(body && typeof body.authorizationUrl === 'string');
	try {
		return {
			authorizationUrl: validateOAuthAuthorizationUrl(body.authorizationUrl),
			expiresAt: body.expiresAt ? new Date(body.expiresAt) : null
		};
	} catch (error) {
		throw new ApiError('invalid', { status: 200, cause: error });
	}
}

/** PUT /connections/{id} (api_key / webhook_url services) → { serviceId, externalAccount, scopes, expiresAt, status } */
export async function saveConnection(serviceId, credentials, account) {
	const body = { credentials };
	if (account) body.account = account;
	return api(path(serviceId), { method: 'PUT', body });
}

/** DELETE /connections/{id} → null */
export async function deleteConnection(serviceId) {
	await api(path(serviceId), { method: 'DELETE' });
}

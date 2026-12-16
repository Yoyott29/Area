import { m } from '#lib/paraglide/messages.js';

/** "every_x_minutes" -> "Every x minutes" */
export function humanize(name) {
	const text = String(name ?? '').replaceAll('_', ' ').trim();
	return text.charAt(0).toUpperCase() + text.slice(1);
}

export function paramCount(node) {
	return Object.keys(node?.params?.properties ?? {}).length;
}

export function authLabel(auth) {
	switch (auth) {
		case 'oauth2':
			return m.services_auth_oauth2();
		case 'api_key':
			return m.services_auth_api_key();
		case 'webhook_url':
			return m.services_auth_webhook_url();
		default:
			return m.services_auth_none();
	}
}

export function authIcon(auth) {
	return { oauth2: 'lock', api_key: 'key', webhook_url: 'webhook' }[auth] ?? 'check';
}

/** 'none' | 'connected' | 'reconnect' | 'disconnected' */
export function connectionState(connections, service) {
	if (service.auth === 'none') return 'none';
	if (connections.needsReconnect(service)) return 'reconnect';
	if (connections.isConnected(service)) return 'connected';
	return 'disconnected';
}

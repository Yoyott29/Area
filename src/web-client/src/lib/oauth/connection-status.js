const STATUSES = new Set(['connected', 'needs_reconnect', 'not_connected']);
const CREDENTIALS = new Set(['user_grant', 'deployment_token', 'none']);

export function parseConnectionStatuses(body) {
	if (!Array.isArray(body)) {
		throw new TypeError('Connection statuses must be an array');
	}

	const statuses = {};
	for (const entry of body) {
		if (
			!entry ||
			typeof entry.serviceId !== 'string' ||
			typeof entry.connectable !== 'boolean' ||
			!STATUSES.has(entry.status) ||
			!CREDENTIALS.has(entry.credential) ||
			(entry.externalAccount !== null && typeof entry.externalAccount !== 'string')
		) {
			throw new TypeError('Connection status entry is invalid');
		}
		statuses[entry.serviceId] = {
			connectable: entry.connectable,
			status: entry.status,
			credential: entry.credential,
			account: entry.externalAccount
		};
	}
	return statuses;
}

// Which sentence the services screen shows: the token the service's automations run on comes first,
// since that is what changes their behaviour.
export function describeConnection(connection) {
	if (connection.status === 'needs_reconnect') return 'needs_reconnect';
	if (connection.credential === 'user_grant') return 'user_grant';
	if (connection.credential === 'deployment_token') return 'deployment_token';
	return 'not_connected';
}

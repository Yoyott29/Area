import { api, expect } from './client.js';

const DEFAULT_OPERATORS = [
	'equals',
	'not_equals',
	'contains',
	'not_contains',
	'starts_with',
	'ends_with',
	'greater_than',
	'less_than',
	'is_empty',
	'is_not_empty',
	'is_true',
	'is_false'
];

function normalizeNode(node) {
	return {
		name: node.name,
		type: node.type,
		description: node.description ?? '',
		default_poll_interval_seconds: node.default_poll_interval_seconds ?? null,
		params: node.params && typeof node.params === 'object' ? node.params : { type: 'object', properties: {} },
		outputs: Array.isArray(node.outputs) ? node.outputs : []
	};
}

function normalizeService(service) {
	return {
		name: service.name,
		display_name: service.display_name,
		auth: service.auth ?? 'none',
		category: service.category || 'other',
		color: service.color || null,
		icon: service.icon || null,
		description: service.description ?? '',
		auth_help: service.auth_help ?? null,
		auth_help_url: service.auth_help_url ?? null,
		credential_fields: Array.isArray(service.credential_fields) ? service.credential_fields : [],
		connection_service: service.connection_service || service.name,
		connectable: service.connectable ?? true,
		actions: service.actions.map(normalizeNode),
		reactions: service.reactions.map(normalizeNode)
	};
}

/**
 * GET /about.json (anonymous), validated and normalized.
 * @returns {Promise<{ services: any[], operators: string[], modes: string[], currentTime: number|null }>}
 */
export async function fetchAbout(signal) {
	const body = await api('/about.json', { auth: false, signal });
	const server = body?.server;
	expect(
		Array.isArray(server?.services) &&
			server.services.every(
				(service) =>
					service &&
					typeof service.name === 'string' &&
					typeof service.display_name === 'string' &&
					Array.isArray(service.actions) &&
					Array.isArray(service.reactions) &&
					[...service.actions, ...service.reactions].every(
						(node) => node && typeof node.type === 'string' && typeof node.name === 'string'
					)
			)
	);
	const operators = Array.isArray(server.conditions?.operators) ? server.conditions.operators : DEFAULT_OPERATORS;
	const modes = Array.isArray(server.conditions?.modes) ? server.conditions.modes : ['rules', 'code'];
	return {
		services: server.services.map(normalizeService),
		operators,
		modes,
		currentTime: typeof server.current_time === 'number' ? server.current_time : null
	};
}

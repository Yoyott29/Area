import { PUBLIC_API_URL } from '$app/env/public';
import { clearAccessToken, getAccessToken } from './auth.js';

export class WorkflowApiError extends Error {
	constructor(kind, { cause, status, body } = {}) {
		super(`Workflow API request failed (${kind})`, { cause });
		this.name = 'WorkflowApiError';
		this.kind = kind;
		this.status = status;
		this.body = body;
	}
}

async function request(path, options = {}) {
	if (!PUBLIC_API_URL) {
		throw new WorkflowApiError('configuration');
	}

	const headers = new Headers(options.headers);
	if (path === '/areas') {
		const accessToken = getAccessToken();
		if (!accessToken) {
			throw new WorkflowApiError('http', { status: 401 });
		}
		headers.set('Authorization', `Bearer ${accessToken}`);
	}

	let response;
	try {
		response = await fetch(`${PUBLIC_API_URL.replace(/\/+$/, '')}${path}`, {
			...options,
			headers
		});
	} catch (error) {
		if (error instanceof Error && error.name === 'AbortError') throw error;
		throw new WorkflowApiError('network', { cause: error });
	}

	let body;
	let responseText;
	try {
		responseText = await response.text();
	} catch (error) {
		throw new WorkflowApiError('invalid_response', {
			cause: error,
			status: response.status
		});
	}

	if (responseText) {
		try {
			body = JSON.parse(responseText);
		} catch (error) {
			if (response.ok) {
				throw new WorkflowApiError('invalid_response', {
					cause: error,
					status: response.status
				});
			}
			body = responseText;
		}
	}

	if (!response.ok) {
		if (response.status === 401) clearAccessToken();
		throw new WorkflowApiError('http', {
			status: response.status,
			body
		});
	}

	return { body, response };
}

export async function loadWorkflowCatalog(signal) {
	const { body } = await request('/about.json', { signal });
	if (
		!Array.isArray(body?.server?.services) ||
		(body.server.conditions !== undefined &&
			!Array.isArray(body.server.conditions?.operators)) ||
		body.server.services.some(
			(service) =>
				!service ||
				typeof service.display_name !== 'string' ||
				!Array.isArray(service.actions) ||
				!Array.isArray(service.reactions) ||
				[...service.actions, ...service.reactions].some(
					(node) =>
						!node ||
						typeof node.type !== 'string' ||
						typeof node.name !== 'string' ||
						typeof node.params !== 'object' ||
						node.params === null ||
						typeof node.params.properties !== 'object' ||
						!Array.isArray(node.outputs)
				)
		)
	) {
		throw new WorkflowApiError('invalid_catalog');
	}
	return body.server;
}

export async function createWorkflow(name, definition) {
	const { body, response } = await request('/areas', {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({ name, definition })
	});
	if (!body || typeof body.id !== 'string') {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

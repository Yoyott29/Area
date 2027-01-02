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
	if (path === '/areas' || path.startsWith('/areas/')) {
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

function isDate(value) {
	return typeof value === 'string' && Number.isFinite(Date.parse(value));
}

function isAreaSummary(area) {
	return (
		area &&
		typeof area.id === 'string' &&
		typeof area.name === 'string' &&
		typeof area.enabled === 'boolean' &&
		typeof area.triggerType === 'string' &&
		isDate(area.updatedAt)
	);
}

function isWorkflow(area, id) {
	return (
		area &&
		area.id === id &&
		typeof area.name === 'string' &&
		typeof area.enabled === 'boolean' &&
		area.definition &&
		typeof area.definition === 'object' &&
		!Array.isArray(area.definition) &&
		isDate(area.updatedAt)
	);
}

function isRunStep(step) {
	return (
		step &&
		typeof step.nodeId === 'string' &&
		typeof step.nodeType === 'string' &&
		typeof step.status === 'string' &&
		Number.isInteger(step.attempts) &&
		(step.errorCode === null || typeof step.errorCode === 'string') &&
		(step.errorMessage === null || typeof step.errorMessage === 'string')
	);
}

function isWorkflowRun(run) {
	return (
		run &&
		typeof run.id === 'string' &&
		typeof run.status === 'string' &&
		typeof run.eventKey === 'string' &&
		isDate(run.createdAt) &&
		(run.nextAttemptAt === null || isDate(run.nextAttemptAt)) &&
		(run.finishedAt === null || isDate(run.finishedAt)) &&
		(run.errorCode === null || typeof run.errorCode === 'string') &&
		Array.isArray(run.steps) &&
		run.steps.every(isRunStep)
	);
}

export async function listWorkflows(signal) {
	const { body, response } = await request('/areas', { signal });
	if (!Array.isArray(body) || !body.every(isAreaSummary)) {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function getWorkflow(id, signal) {
	const { body, response } = await request(`/areas/${encodeURIComponent(id)}`, { signal });
	if (!isWorkflow(body, id)) {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function updateWorkflowEnabled(id, enabled) {
	const { body, response } = await request(`/areas/${encodeURIComponent(id)}`, {
		method: 'PATCH',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({ enabled })
	});
	if (!body || body.id !== id || typeof body.enabled !== 'boolean') {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function updateWorkflow(id, name, definition) {
	const { body, response } = await request(`/areas/${encodeURIComponent(id)}`, {
		method: 'PATCH',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({ name, definition })
	});
	if (!isWorkflow(body, id)) {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function deleteWorkflow(id) {
	await request(`/areas/${encodeURIComponent(id)}`, { method: 'DELETE' });
}

export async function listWorkflowRuns(id, signal) {
	const { body, response } = await request(`/areas/${encodeURIComponent(id)}/runs`, {
		signal
	});
	if (!Array.isArray(body) || !body.every(isWorkflowRun)) {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function triggerWorkflowRun(id) {
	const { body, response } = await request(`/areas/${encodeURIComponent(id)}/runs`, {
		method: 'POST'
	});
	if (!body || typeof body.id !== 'string' || typeof body.status !== 'string') {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

export async function replayWorkflowRun(id, runId) {
	const { body, response } = await request(
		`/areas/${encodeURIComponent(id)}/runs/${encodeURIComponent(runId)}/replay`,
		{ method: 'POST' }
	);
	if (!body || body.id !== runId || typeof body.status !== 'string') {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

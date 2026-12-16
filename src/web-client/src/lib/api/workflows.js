import { api, expect } from './client.js';

const path = (id) => `/areas/${encodeURIComponent(id)}`;

/** GET /areas → [{ id, name, enabled, triggerType, updatedAt, lastRunStatus, lastRunAt, createdAt, settings, nodeCount, services }] */
export async function listWorkflows(signal) {
	const body = await api('/areas', { signal });
	expect(Array.isArray(body) && body.every((area) => area && typeof area.id === 'string'));
	return body;
}

/** GET /areas/{id} → { id, name, enabled, definition, createdAt, updatedAt, lastRunStatus, lastRunAt } */
export async function getWorkflow(id, signal) {
	const body = await api(path(id), { signal });
	expect(body && typeof body.id === 'string' && body.definition && typeof body.definition === 'object');
	return body;
}

/** POST /areas { name, definition } → AreaResponse. 400 → ApiError with fieldErrors/codes. */
export async function createWorkflow(name, definition) {
	const body = await api('/areas', { method: 'POST', body: { name, definition } });
	expect(body && typeof body.id === 'string', 201);
	return body;
}

/** PUT /areas/{id} { name, definition } → AreaResponse (full edit, same validation as create). */
export async function updateWorkflow(id, name, definition) {
	return api(path(id), { method: 'PUT', body: { name, definition } });
}

/** PATCH /areas/{id} { enabled?, name? } → AreaResponse */
export async function patchWorkflow(id, changes) {
	return api(path(id), { method: 'PATCH', body: changes });
}

/** DELETE /areas/{id} */
export async function deleteWorkflow(id) {
	await api(path(id), { method: 'DELETE' });
}

/** POST /areas/{id}/runs → { id, status } (manual run: acts on the latest event even if already seen). */
export async function runWorkflowNow(id) {
	return api(`${path(id)}/runs`, { method: 'POST' });
}

/** GET /areas/{id}/runs?limit= → [RunResponse], newest first. */
export async function listWorkflowRuns(id, { limit = 20, signal } = {}) {
	const body = await api(`${path(id)}/runs?limit=${limit}`, { signal });
	expect(Array.isArray(body));
	return body;
}

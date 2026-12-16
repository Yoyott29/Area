import { api, expect } from './client.js';

/**
 * GET /runs?limit=&status= → runs of all the user's workflows, newest first (each with areaId, areaName).
 * @param {{ limit?: number, status?: string, signal?: AbortSignal }} [options]
 */
export async function listRuns({ limit = 50, status, signal } = {}) {
	const query = new URLSearchParams({ limit: String(limit) });
	if (status) query.set('status', status);
	const body = await api(`/runs?${query}`, { signal });
	expect(Array.isArray(body));
	return body;
}

/** GET /stats → { areas, enabledAreas, connections, runs24h, succeeded24h, failed24h, runsPerDay: [{ date, succeeded, failed }] } */
export async function getStats(signal) {
	const body = await api('/stats', { signal });
	expect(body && typeof body === 'object' && Array.isArray(body.runsPerDay ?? []));
	return { ...body, runsPerDay: body.runsPerDay ?? [] };
}

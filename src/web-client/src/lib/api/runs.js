import { PUBLIC_API_URL } from '$app/env/public';
import { isRunDetail, isRunPage, runsQuery } from '#lib/runs/helpers.js';
import { clearAccessToken, getAccessToken } from './auth.js';
import { readResponseBody } from './response-body.js';
import { WorkflowApiError } from './workflows.js';

async function get(path, isExpected, signal) {
	if (!PUBLIC_API_URL) throw new WorkflowApiError('configuration');
	const accessToken = getAccessToken();
	if (!accessToken) throw new WorkflowApiError('http', { status: 401 });

	let response;
	let body;
	try {
		response = await fetch(`${PUBLIC_API_URL.replace(/\/+$/, '')}${path}`, {
			headers: { Authorization: `Bearer ${accessToken}` },
			signal
		});
		body = await readResponseBody(response);
	} catch (error) {
		if (error instanceof Error && error.name === 'AbortError') throw error;
		if (error instanceof SyntaxError) {
			throw new WorkflowApiError('invalid_response', { cause: error, status: response.status });
		}
		throw new WorkflowApiError('network', { cause: error });
	}

	if (!response.ok) {
		if (response.status === 401) clearAccessToken();
		throw new WorkflowApiError('http', { status: response.status, body });
	}
	if (!isExpected(body)) {
		throw new WorkflowApiError('invalid_response', { status: response.status });
	}
	return body;
}

/** One page of the runs of every automation, newest first: `{ items, nextCursor }`. */
export function listRuns({ areaId, status, limit, cursor, signal } = {}) {
	return get(`/runs${runsQuery({ areaId, status, limit, cursor })}`, isRunPage, signal);
}

/** One run as it is now. Unlike the list, this route serves no name, branch or duration. */
export function getRun(areaId, runId, signal) {
	return get(
		`/areas/${encodeURIComponent(areaId)}/runs/${encodeURIComponent(runId)}`,
		isRunDetail,
		signal
	);
}

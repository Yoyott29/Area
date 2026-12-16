import { PUBLIC_API_URL } from '$app/env/public';
import { m } from '#lib/paraglide/messages.js';
import { clearAccessToken, getAccessToken } from './auth.js';
import { readResponseBody } from './response-body.js';

/**
 * Every API failure. `kind`:
 * - `network`: the API could not be reached (server down, CORS, offline)
 * - `http`: the API answered with a non-2xx status (`status`, `body`, `fieldErrors`, `codes`, `code`)
 * - `config`: PUBLIC_API_URL is empty
 * - `invalid`: a 2xx answer whose body is not the expected JSON
 */
export class ApiError extends Error {
	constructor(kind, { status = 0, body = null, cause } = {}) {
		super(`API request failed (${kind}${status ? ` ${status}` : ''})`, { cause });
		this.name = 'ApiError';
		this.kind = kind;
		this.status = status;
		this.body = body;
		const isObject = body && typeof body === 'object';
		/** Validation messages by field path, from `{ errors: { path: [msg] } }`. */
		this.fieldErrors = isObject && body.errors && typeof body.errors === 'object' ? body.errors : {};
		/** Stable validation codes by field path, from `{ codes: { path: [code] } }`. */
		this.codes = isObject && body.codes && typeof body.codes === 'object' ? body.codes : {};
		/** ProblemDetails `code` extension (e.g. "service_not_connectable"), if any. */
		this.code = isObject && typeof body.code === 'string' ? body.code : null;
		/** ProblemDetails `detail` or `title`, if any (server-side message, French). */
		this.detail = isObject ? (body.detail ?? body.title ?? null) : typeof body === 'string' ? body : null;
	}

	get isValidation() {
		return this.kind === 'http' && this.status === 400 && Object.keys(this.fieldErrors).length > 0;
	}
}

export function apiBaseUrl() {
	return (PUBLIC_API_URL || '').replace(/\/+$/, '');
}

/**
 * Calls the AREA API and returns the parsed JSON body (null for an empty body, e.g. 204).
 * Sends the bearer token unless `auth` is false. A 401 on an authenticated call clears the session.
 * AbortError from `signal` is rethrown untouched: check `isAbortError(error)` before reporting.
 *
 * @param {string} path e.g. '/areas'
 * @param {{ method?: string, body?: any, signal?: AbortSignal, auth?: boolean, headers?: Record<string,string> }} [options]
 */
export async function api(path, { method = 'GET', body, signal, auth = true, headers = {} } = {}) {
	const base = apiBaseUrl();
	if (!base) throw new ApiError('config');

	const requestHeaders = new Headers(headers);
	requestHeaders.set('Accept', 'application/json');
	if (body !== undefined) requestHeaders.set('Content-Type', 'application/json');
	if (auth) {
		const token = getAccessToken();
		if (!token) throw new ApiError('http', { status: 401 });
		requestHeaders.set('Authorization', `Bearer ${token}`);
	}

	let response;
	try {
		response = await fetch(`${base}${path}`, {
			method,
			headers: requestHeaders,
			body: body === undefined ? undefined : JSON.stringify(body),
			signal
		});
	} catch (error) {
		if (isAbortError(error)) throw error;
		throw new ApiError('network', { cause: error });
	}

	let data;
	try {
		data = await readResponseBody(response);
	} catch (error) {
		if (isAbortError(error)) throw error;
		throw new ApiError('invalid', { status: response.status, cause: error });
	}

	if (!response.ok) {
		if (response.status === 401 && auth) clearAccessToken();
		throw new ApiError('http', { status: response.status, body: data });
	}
	return data;
}

export function isAbortError(error) {
	return error instanceof Error && error.name === 'AbortError';
}

/** Throws ApiError('invalid') when `check` is false: use it to validate response shapes. */
export function expect(check, status = 200) {
	if (!check) throw new ApiError('invalid', { status });
}

/** A user-facing, localized sentence for any error thrown by `api()` (or anything else). */
export function errorMessage(error) {
	if (!(error instanceof ApiError)) return m.common_error_unexpected();
	switch (error.kind) {
		case 'network':
			return m.common_error_network();
		case 'config':
			return m.common_error_config();
		case 'invalid':
			return m.common_error_invalid();
	}
	switch (error.status) {
		case 400:
			return m.common_error_validation();
		case 401:
			return m.common_error_unauthorized();
		case 403:
			return m.common_error_forbidden();
		case 404:
			return m.common_error_not_found();
		case 409:
			return m.common_error_conflict();
		default:
			return m.common_error_server({ status: error.status });
	}
}

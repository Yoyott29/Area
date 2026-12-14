import { PUBLIC_API_URL } from '$app/env/public';
import { writable } from 'svelte/store';
import { readResponseBody } from './response-body.js';

let accessToken = null;
export const isAuthenticated = writable(false);

export class AuthNetworkError extends Error {
	constructor(cause) {
		super('Unable to reach the authentication server', { cause });
		this.name = 'AuthNetworkError';
	}
}

export class AuthConfigurationError extends Error {
	constructor() {
		super('The API URL is not configured');
		this.name = 'AuthConfigurationError';
	}
}

export class AuthResponseError extends Error {
	constructor(cause) {
		super('The authentication server returned an invalid response', { cause });
		this.name = 'AuthResponseError';
	}
}

async function request(path, options) {
	if (!PUBLIC_API_URL) throw new AuthConfigurationError();

	let response;
	try {
		response = await fetch(`${PUBLIC_API_URL.replace(/\/+$/, '')}${path}`, options);
	} catch (error) {
		throw new AuthNetworkError(error);
	}

	let data;
	try {
		data = await readResponseBody(response);
	} catch (error) {
		if (error instanceof SyntaxError) throw new AuthResponseError(error);
		throw new AuthNetworkError(error);
	}

	return response.ok ? { data, response } : { error: data, response };
}

function postAuth(path, email, password) {
	return request(path, {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({ email, password })
	});
}

export async function loginWithPassword(email, password) {
	const result = await postAuth('/auth/login', email, password);
	if (!result.response.ok) {
		if (result.response.status === 401) clearAccessToken();
		return result;
	}

	const token = result.data?.accessToken;
	if (typeof token !== 'string' || !token) {
		throw new AuthResponseError(new Error('The response contains no access token'));
	}
	accessToken = token;

	const user = await getCurrentUser();
	if (!user.response.ok) return user;
	isAuthenticated.set(true);
	return { ...result, user: user.data };
}

export async function registerWithPassword(email, password) {
	return postAuth('/auth/register', email, password);
}

export async function getCurrentUser() {
	if (!accessToken) {
		throw new AuthResponseError(new Error('No access token is available'));
	}

	const result = await request('/me', {
		headers: { Authorization: `Bearer ${accessToken}` }
	});
	if (!result.response.ok && result.response.status === 401) clearAccessToken();
	return result;
}

export function getAccessToken() {
	return accessToken;
}

export function clearAccessToken() {
	accessToken = null;
	isAuthenticated.set(false);
}

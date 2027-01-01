import { PUBLIC_API_URL } from '$app/env/public';
import { writable } from 'svelte/store';
import { readResponseBody } from './response-body.js';
import { validateOAuthAuthorizationUrl } from '#lib/oauth/authorization-url.js';

// The state of a provider sign-in started in this tab. The callback page only accepts a code that comes
// back with this state, so a link carrying someone else's sign-in cannot log this browser in.
const LOGIN_STATE_KEY = 'area:login-state';

// The access token is kept in sessionStorage: it survives a reload or an address typed in the same tab,
// stays out of other tabs, and is dropped when the tab closes. Nothing is stored on the server render.
const ACCESS_TOKEN_KEY = 'area:access-token';

function readStoredToken() {
	try {
		return typeof sessionStorage === 'undefined' ? null : sessionStorage.getItem(ACCESS_TOKEN_KEY);
	} catch {
		// Storage can be disabled by the browser: the token then lives in memory only, as before.
		return null;
	}
}

function storeToken(token) {
	try {
		if (token) sessionStorage.setItem(ACCESS_TOKEN_KEY, token);
		else sessionStorage.removeItem(ACCESS_TOKEN_KEY);
	} catch {
		// Same as above: no storage, memory only.
	}
}

let accessToken = readStoredToken();
export const isAuthenticated = writable(Boolean(accessToken));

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
	return acceptToken(await postAuth('/auth/login', email, password));
}

// Keeps the access token of a successful login response, then loads the signed-in user.
async function acceptToken(result) {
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
	storeToken(token);
	isAuthenticated.set(true);
	return { ...result, user: user.data };
}

/** The identity providers the API offers for sign-in (for example "google"). */
export async function listLoginProviders() {
	const result = await request('/auth/oidc/providers', {});
	if (!result.response.ok || !Array.isArray(result.data?.providers)) return [];
	return result.data.providers.filter((id) => typeof id === 'string' && id);
}

/** Asks the API where to send the browser to sign in with a provider, and remembers the state. */
export async function startProviderLogin(providerId) {
	const result = await request(`/auth/oidc/${encodeURIComponent(providerId)}/start`, {});
	if (!result.response.ok) return result;

	let authorizationUrl;
	try {
		authorizationUrl = validateOAuthAuthorizationUrl(result.data?.authorizationUrl);
	} catch (error) {
		throw new AuthResponseError(error);
	}
	const state = new URL(authorizationUrl).searchParams.get('state');
	if (!state) throw new AuthResponseError(new Error('The provider URL carries no state'));
	sessionStorage.setItem(LOGIN_STATE_KEY, state);
	return { ...result, authorizationUrl };
}

/** Trades the one-time code the API sent back for an access token. */
export async function finishProviderLogin(code, state) {
	const expected = sessionStorage.getItem(LOGIN_STATE_KEY);
	sessionStorage.removeItem(LOGIN_STATE_KEY);
	if (!expected || expected !== state) return { stateMismatch: true };

	return acceptToken(
		await request('/auth/oidc/token', {
			method: 'POST',
			headers: { 'Content-Type': 'application/json' },
			body: JSON.stringify({ code, state })
		})
	);
}

export async function registerWithPassword(email, password) {
	return postAuth('/auth/register', email, password);
}

/** Asks for a new confirmation link. The API answers 202 whether or not the address has an account. */
export async function resendConfirmation(email) {
	return request('/auth/confirm/resend', {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify({ email })
	});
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
	storeToken(null);
	isAuthenticated.set(false);
}

import { PUBLIC_API_URL } from '$app/env/public';

let accessToken = null;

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

async function postAuth(path, email, password) {
	if (!PUBLIC_API_URL) throw new AuthConfigurationError();

	let response;
	try {
		response = await fetch(`${PUBLIC_API_URL.replace(/\/+$/, '')}${path}`, {
			method: 'POST',
			headers: { 'Content-Type': 'application/json' },
			body: JSON.stringify({ email, password })
		});
	} catch (error) {
		throw new AuthNetworkError(error);
	}

	let data;
	try {
		data = await response.json();
	} catch (error) {
		if (response.ok) throw error;
	}

	return response.ok ? { data, response } : { error: data, response };
}

export async function loginWithPassword(email, password) {
	const result = await postAuth('/auth/login', email, password);
	if (result.response.ok) {
		if (typeof result.data?.accessToken !== 'string' || !result.data.accessToken) {
			throw new Error('The authentication server returned no access token');
		}
		accessToken = result.data.accessToken;
	} else if (result.response.status === 401) {
		accessToken = null;
	}
	return result;
}

export function registerWithPassword(email, password) {
	return postAuth('/auth/register', email, password);
}

export function getAccessToken() {
	return accessToken;
}

export function clearAccessToken() {
	accessToken = null;
}

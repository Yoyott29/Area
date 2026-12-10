import { PUBLIC_API_URL } from '$app/env/public';

let accessToken = null;

export class AuthNetworkError extends Error {
	constructor(cause) {
		super('Unable to reach the authentication server', { cause });
		this.name = 'AuthNetworkError';
	}
}

async function postAuth(path, email, password) {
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

	const data = await response.json();
	return response.ok
		? { data, response }
		: { error: data, response };
}

export async function loginWithPassword(email, password) {
	const result = await postAuth('/auth/login', email, password);
	accessToken = result.data?.accessToken ?? null;
	return result;
}

export async function registerWithPassword(email, password) {
	return postAuth('/auth/register', email, password);
}

export function getAccessToken() {
	return accessToken;
}

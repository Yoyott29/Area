const LOCAL_HOSTS = new Set(['localhost', '127.0.0.1', '[::1]']);

export function validateOAuthAuthorizationUrl(value) {
	if (typeof value !== 'string') {
		throw new TypeError('OAuth authorization URL must be a string');
	}

	let url;
	try {
		url = new URL(value);
	} catch (error) {
		throw new TypeError('OAuth authorization URL is invalid', { cause: error });
	}

	const isLocalHttp = url.protocol === 'http:' && LOCAL_HOSTS.has(url.hostname);
	if (
		(url.protocol !== 'https:' && !isLocalHttp) ||
		url.username ||
		url.password
	) {
		throw new TypeError('OAuth authorization URL must use HTTPS or local HTTP');
	}

	return url.href;
}

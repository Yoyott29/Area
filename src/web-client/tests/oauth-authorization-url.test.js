import assert from 'node:assert/strict';
import test from 'node:test';
import { validateOAuthAuthorizationUrl } from '../src/lib/oauth/authorization-url.js';

test('accepts HTTPS provider authorization URLs', () => {
	assert.equal(
		validateOAuthAuthorizationUrl('https://accounts.example.test/oauth?state=abc'),
		'https://accounts.example.test/oauth?state=abc'
	);
});

test('allows HTTP only for local OAuth development providers', () => {
	assert.equal(
		validateOAuthAuthorizationUrl('http://localhost:4321/authorize'),
		'http://localhost:4321/authorize'
	);
});

test('rejects insecure remote URLs, credentials, and non-web protocols', () => {
	for (const url of [
		'http://provider.example.test/authorize',
		'https://user:password@provider.example.test/authorize',
		'javascript:alert(1)'
	]) {
		assert.throws(() => validateOAuthAuthorizationUrl(url), TypeError);
	}
});

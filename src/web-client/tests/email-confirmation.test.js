import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import test from 'node:test';
import { describeAuthRefusal, readConfirmation } from '../src/lib/api/validation-messages.js';

// auth.js imports two modules only the app build provides; these stand in for them.
const stubs = {
	'$app/env/public': "export const PUBLIC_API_URL = 'http://api.test/';",
	'svelte/store': 'export const writable = () => ({ set() {} });'
};
registerHooks({
	resolve(specifier, context, nextResolve) {
		if (!(specifier in stubs)) return nextResolve(specifier, context);
		return { url: `data:text/javascript,${encodeURIComponent(stubs[specifier])}`, shortCircuit: true };
	}
});
const { resendConfirmation } = await import('../src/lib/api/auth.js');

const refusal = (status, code, headers) =>
	describeAuthRefusal({ response: new Response(null, { status, headers }), error: { code } });

test('tells an unconfirmed account apart from other refusals', () => {
	assert.deepEqual(refusal(403, 'email_not_confirmed'), { key: 'auth_email_not_confirmed', values: {} });
	assert.equal(refusal(403, 'other'), null);
	assert.equal(refusal(401), null);
});

test('gives the Retry-After seconds of a rate limit', () => {
	assert.deepEqual(refusal(429, 'rate_limited', { 'Retry-After': '42' }), {
		key: 'auth_rate_limited',
		values: { seconds: '42' }
	});
	assert.equal(refusal(429, 'rate_limited').key, 'auth_rate_limited_generic');
	assert.equal(refusal(429, 'other', { 'Retry-After': '42' }), null);
});

test('reads the confirmed query parameter', () => {
	assert.equal(readConfirmation('true'), true);
	assert.equal(readConfirmation('false'), false);
	assert.equal(readConfirmation(null), null);
	assert.equal(readConfirmation('yes'), null);
});

test('posts the address to the resend route and accepts an empty 202', async (t) => {
	const fetch = t.mock.method(globalThis, 'fetch', async () => new Response(null, { status: 202 }));

	const result = await resendConfirmation('alice@example.com');

	assert.equal(result.response.status, 202);
	const [url, options] = fetch.mock.calls[0].arguments;
	assert.equal(url, 'http://api.test/auth/confirm/resend');
	assert.equal(options.method, 'POST');
	assert.deepEqual(JSON.parse(options.body), { email: 'alice@example.com' });
});

test('has every message of the sign-in form in both dictionaries', () => {
	const source = readFileSync(new URL('../src/lib/components/AuthForm.svelte', import.meta.url), 'utf8');
	const used = [...source.matchAll(/\bm\.(\w+)\(/g)].map(([, key]) => key);
	used.push('auth_email_not_confirmed', 'auth_rate_limited', 'auth_rate_limited_generic');

	for (const locale of ['en', 'fr']) {
		const url = new URL(`../messages/${locale}.json`, import.meta.url);
		const dictionary = JSON.parse(readFileSync(url, 'utf8'));
		for (const key of used) assert.equal(typeof dictionary[key], 'string', `${locale}.json has no ${key}`);
	}
});

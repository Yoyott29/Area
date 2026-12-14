import assert from 'node:assert/strict';
import test from 'node:test';
import { readResponseBody } from '../src/lib/api/response-body.js';

test('reads an empty error response without throwing', async () => {
	const response = new Response(null, { status: 401 });

	assert.equal(await readResponseBody(response), null);
});

test('preserves non-JSON error text for status-based handling', async () => {
	const response = new Response('Unauthorized', {
		status: 401,
		headers: { 'Content-Type': 'text/plain' }
	});

	assert.equal(await readResponseBody(response), 'Unauthorized');
});

test('rejects a malformed successful response', async () => {
	const response = new Response('not json', { status: 200 });

	await assert.rejects(readResponseBody(response), SyntaxError);
});

import assert from 'node:assert/strict';
import test from 'node:test';
import {
	describeConnection,
	parseConnectionStatuses
} from '../src/lib/oauth/connection-status.js';

const github = {
	serviceId: 'github',
	connectable: true,
	status: 'connected',
	externalAccount: 'octocat',
	credential: 'user_grant'
};

test('indexes the statuses by service id', () => {
	assert.deepEqual(parseConnectionStatuses([github]), {
		github: { connectable: true, status: 'connected', credential: 'user_grant', account: 'octocat' }
	});
});

test('rejects a body that is not a list of statuses', () => {
	for (const body of [
		null,
		{ github },
		[{ ...github, status: 'linked' }],
		[{ ...github, credential: 'token' }],
		[{ ...github, connectable: 'yes' }],
		[{ ...github, externalAccount: 42 }]
	]) {
		assert.throws(() => parseConnectionStatuses(body), TypeError);
	}
});

test('says which token the automations use', () => {
	assert.equal(describeConnection({ status: 'connected', credential: 'user_grant' }), 'user_grant');
	assert.equal(
		describeConnection({ status: 'not_connected', credential: 'deployment_token' }),
		'deployment_token'
	);
	assert.equal(describeConnection({ status: 'not_connected', credential: 'none' }), 'not_connected');
	assert.equal(describeConnection({ status: 'needs_reconnect', credential: 'none' }), 'needs_reconnect');
});

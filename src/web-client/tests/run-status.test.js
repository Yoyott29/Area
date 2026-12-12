import assert from 'node:assert/strict';
import test from 'node:test';
import { getDisplayedRunStatus } from '../src/lib/automations/run-status.js';

test('shows a failed run when any step failed, even if the run is marked succeeded', () => {
	assert.equal(
		getDisplayedRunStatus({
			status: 'succeeded',
			steps: [{ status: 'succeeded' }, { status: 'failed' }]
		}),
		'failed'
	);
});

test('preserves the run status when no step failed', () => {
	assert.equal(
		getDisplayedRunStatus({
			status: 'running',
			steps: [{ status: 'succeeded' }, { status: 'running' }]
		}),
		'running'
	);
});

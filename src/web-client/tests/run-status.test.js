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

test('keeps a run that exhausted its attempts as dead_letter, apart from a failed one', () => {
	assert.equal(
		getDisplayedRunStatus({
			status: 'dead_letter',
			steps: [{ status: 'failed' }]
		}),
		'dead_letter'
	);
});

test('keeps a run waiting for a retry as waiting_retry, even with a failed step', () => {
	assert.equal(
		getDisplayedRunStatus({
			status: 'waiting_retry',
			steps: [{ status: 'failed' }]
		}),
		'waiting_retry'
	);
});

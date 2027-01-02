import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import {
	copyText,
	readHookUrl,
	readSettings,
	rememberAttempts,
	retryChange,
	saveSettings
} from '../src/lib/api/workflow-settings.js';

const area = { retryMaxAttempts: 1, notifyOnFailure: false };

test('reads the two settings, both bounds included', () => {
	assert.deepEqual(readSettings(area), area);
	assert.equal(readSettings({ ...area, retryMaxAttempts: 6 }).retryMaxAttempts, 6);
});

test('refuses invalid settings instead of inventing them', () => {
	for (const retryMaxAttempts of [0, 7, 2.5, '3']) {
		assert.equal(readSettings({ ...area, retryMaxAttempts }), null);
	}
	assert.equal(readSettings({ retryMaxAttempts: 2, notifyOnFailure: 'yes' }), null);
	// An unknown key is no setting: the payload simply carries no count, which means inherit.
	assert.deepEqual(readSettings({ retryOnFailure: true, notifyOnFailure: true }), {
		retryMaxAttempts: null,
		notifyOnFailure: true
	});
});

test('maps the retry switch to an attempt count and restores the earlier one', () => {
	assert.deepEqual(retryChange(false, 5), { retryMaxAttempts: 1 });
	assert.deepEqual(retryChange(true, 5), { retryMaxAttempts: 5 });
	assert.deepEqual(retryChange(true), { retryMaxAttempts: 3 });
	assert.equal(rememberAttempts(5), 5);
	assert.equal(rememberAttempts(1, 5), 5);
	assert.equal(rememberAttempts(undefined), 3);
});

test('reads the hook address only when it is a string', () => {
	assert.equal(readHookUrl({ hookUrl: 'https://x/hooks/a' }), 'https://x/hooks/a');
	assert.equal(readHookUrl({}), '');
});

test('confirms a save by reading the area back', async () => {
	const sent = [];
	const result = await saveSettings(
		'a',
		{ notifyOnFailure: true },
		{
			patch: async (...args) => sent.push(args),
			load: async () => ({ ...area, notifyOnFailure: true })
		}
	);
	assert.deepEqual(sent, [['a', { notifyOnFailure: true }]]);
	assert.equal(result.notifyOnFailure, true);
});

test('fails a save the server ignored or does not return', async () => {
	for (const stored of [area, {}]) {
		await assert.rejects(
			saveSettings(
				'a',
				{ notifyOnFailure: true },
				{ patch: async () => {}, load: async () => stored }
			)
		);
	}
});

test('copies with the clipboard, and selects the text when it cannot', async () => {
	let selected = 0;
	const select = () => selected++;
	assert.equal(await copyText('u', { writeText: async () => {} }, select), 'copied');
	assert.equal(selected, 0);
	assert.equal(await copyText('u', undefined, select), 'manual');
	const refusing = { writeText: () => Promise.reject(new Error('denied')) };
	assert.equal(await copyText('u', refusing, select), 'manual');
	assert.equal(selected, 2);
});

test('both catalogues hold the same settings keys', async () => {
	const [en, fr] = await Promise.all(
		['en', 'fr'].map(async (locale) => {
			const url = new URL(`../messages/${locale}.json`, import.meta.url);
			const keys = Object.keys(JSON.parse(await readFile(url, 'utf8')));
			return keys.filter((key) => key.startsWith('wf_settings_')).sort();
		})
	);
	assert.equal(en.length, 18);
	assert.deepEqual(en, fr);
});

test('an absent count and an absent flag are values, not missing settings', () => {
	// The server omits retryMaxAttempts while the automation follows its own setting, and omits
	// notifyOnFailure while it is off, which is the shape of a default automation.
	assert.deepEqual(readSettings({}), { retryMaxAttempts: null, notifyOnFailure: false });
	assert.deepEqual(readSettings({ name: 'a', hookUrl: 'https://x/hooks/a' }), {
		retryMaxAttempts: null,
		notifyOnFailure: false
	});
});

test('confirms a save against a server that omits the flag once it is off', async () => {
	const sent = [];
	const result = await saveSettings('a1', { notifyOnFailure: false }, {
		patch: async (id, change) => {
			sent.push([id, change]);
		},
		load: async () => ({ retryMaxAttempts: 2 })
	});
	assert.deepEqual(sent, [['a1', { notifyOnFailure: false }]]);
	assert.equal(result.notifyOnFailure, false);
});

test('a count coming from the server reads as off and restores the remembered attempt count', () => {
	const settings = readSettings({});
	assert.equal(settings.retryMaxAttempts, null);
	assert.equal(settings.retryMaxAttempts > 1, false);
	assert.equal(rememberAttempts(settings.retryMaxAttempts), 3);
});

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

test('refuses missing or invalid settings instead of inventing them', () => {
	for (const retryMaxAttempts of [undefined, 0, 7, 2.5, '3']) {
		assert.equal(readSettings({ ...area, retryMaxAttempts }), null);
	}
	assert.equal(readSettings({ retryMaxAttempts: 2 }), null);
	assert.equal(readSettings({ retryOnFailure: true, notifyOnFailure: true }), null);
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
	assert.equal(en.length, 17);
	assert.deepEqual(en, fr);
});

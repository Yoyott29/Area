import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import test from 'node:test';
import {
	appendRuns,
	errorSummary,
	formatDate,
	formatDuration,
	isRunDetail,
	isRunPage,
	mergeRun,
	readRuns,
	runsQuery,
	startPaging
} from '../src/lib/runs/helpers.js';

// The example the server documents for GET /runs (RunEndpoints.RunPageAnswer).
const documentedRun = {
	id: '5c1d8e47-92b3-4d6a-8f1e-7a2b9c3d4e50',
	areaId: 'c4a9e3d2-18b7-4f60-b5a1-92d7e6f03b18',
	areaName: 'Prévenir quand alice ouvre une issue',
	status: 'succeeded',
	branch: 'then',
	eventKey: 'poll:2026-12-13T09:10:00.0000000+00:00',
	createdAt: '2026-12-13T09:10:00+00:00',
	nextAttemptAt: null,
	finishedAt: '2026-12-13T09:10:01.25+00:00',
	durationMs: 1250,
	errorCode: null,
	steps: [
		{
			nodeId: 'trigger',
			nodeType: 'github.new_issue',
			status: 'succeeded',
			attempts: 1,
			errorCode: null,
			errorMessage: null
		}
	]
};

const at = (minute, status) => ({
	id: `run-${minute}`,
	status,
	createdAt: new Date(Date.UTC(2026, 11, 13, 9, minute)).toISOString()
});

// GET /runs over a fixed list: one status at most, newest first, a cursor until the last page.
function fakeApi(runs) {
	const calls = [];
	return {
		calls,
		async fetchPage({ status, cursor, limit }) {
			calls.push({ status, cursor, limit });
			const matching = runs
				.filter((run) => status === null || run.status === status)
				.sort((a, b) => b.createdAt.localeCompare(a.createdAt));
			const start = Number(cursor ?? 0);
			const end = start + limit;
			return {
				items: matching.slice(start, end),
				nextCursor: end < matching.length ? String(end) : null
			};
		}
	};
}

async function readAll(filter, api, size) {
	const pages = [];
	let paging = startPaging(filter);
	let hasMore = true;
	while (hasMore && pages.length < 20) {
		const page = await readRuns(paging, api.fetchPage, size);
		pages.push(page.items.map((run) => run.id));
		({ paging, hasMore } = page);
	}
	return pages;
}

const mixedRuns = [
	at(1, 'failed'),
	at(2, 'succeeded'),
	at(3, 'dead_letter'),
	at(4, 'queued'),
	at(5, 'failed'),
	at(6, 'waiting_retry'),
	at(7, 'dead_letter'),
	at(8, 'running'),
	at(9, 'failed')
];

test('sends only the query parameters that are set', () => {
	assert.equal(runsQuery(), '');
	assert.equal(runsQuery({ status: null, cursor: null, limit: 20 }), '?limit=20');
	assert.equal(
		runsQuery({ areaId: 'a b', status: 'failed', limit: 5, cursor: '12_ab' }),
		'?areaId=a+b&status=failed&limit=5&cursor=12_ab'
	);
});

test('reads the unfiltered list page by page without asking for a status', async () => {
	const api = fakeApi(mixedRuns);

	assert.deepEqual(await readAll('all', api, 4), [
		['run-9', 'run-8', 'run-7', 'run-6'],
		['run-5', 'run-4', 'run-3', 'run-2'],
		['run-1']
	]);
	assert.deepEqual(
		api.calls.map((call) => [call.status, call.cursor]),
		[
			[null, null],
			[null, '4'],
			[null, '8']
		]
	);
});

test('the failed filter merges failed and dead_letter by date across pages', async () => {
	assert.deepEqual(await readAll('failed', fakeApi(mixedRuns), 2), [
		['run-9', 'run-7'],
		['run-5', 'run-3'],
		['run-1']
	]);
});

test('the running filter covers every run that has not ended, the succeeded one only successes', async () => {
	assert.deepEqual(await readAll('running', fakeApi(mixedRuns), 20), [['run-8', 'run-6', 'run-4']]);
	assert.deepEqual(await readAll('succeeded', fakeApi(mixedRuns), 20), [['run-2']]);
});

test('a filter without runs gives one empty page and no next one', async () => {
	const page = await readRuns(startPaging('failed'), fakeApi([]).fetchPage, 20);

	assert.deepEqual([page.items, page.hasMore], [[], false]);
});

test('a page that failed can be read again from the same place', async () => {
	const api = fakeApi(mixedRuns);
	const first = await readRuns(startPaging('all'), api.fetchPage, 4);
	await assert.rejects(
		readRuns(first.paging, () => Promise.reject(new Error('offline')), 4),
		/offline/
	);
	const second = await readRuns(first.paging, api.fetchPage, 4);

	assert.deepEqual(
		second.items.map((run) => run.id),
		['run-5', 'run-4', 'run-3', 'run-2']
	);
});

test('keeps a run once, in its latest state, when two pages hold it', () => {
	assert.deepEqual(appendRuns([at(2, 'queued')], [at(2, 'running'), at(1, 'running')]), [
		at(2, 'running'),
		at(1, 'running')
	]);
});

test('writes durations with the unit that fits', () => {
	const cases = [
		[0, '0 ms'],
		[999, '999 ms'],
		[1000, '1 s'],
		[1250, '1.3 s'],
		[59_400, '59 s'],
		[59_600, '1 min'],
		[125_000, '2 min 5 s'],
		[3_599_900, '1 h'],
		[3_840_000, '1 h 4 min'],
		[null, ''],
		[-1, '']
	];
	for (const [ms, text] of cases) assert.equal(formatDuration(ms), text, String(ms));
	assert.equal(formatDuration(1250, 'fr'), '1,3 s');
});

test('writes dates in UTC whatever the offset', () => {
	assert.match(formatDate('2026-12-13T01:10:05+02:00', 'en'), /Dec 12, 2026.*11:10:05/);
});

test('sums up the error of a run with the step that failed', () => {
	const step = { nodeId: 'notify', status: 'failed', errorCode: 'http_500' };

	assert.equal(errorSummary({ errorCode: null, steps: [] }), '');
	assert.equal(errorSummary({ errorCode: 'invalid_definition', steps: [] }), 'invalid_definition');
	assert.equal(errorSummary({ errorCode: null, steps: [step] }), 'notify · http_500');
});

test('accepts the page the server documents and refuses another shape', () => {
	assert.equal(isRunPage({ items: [documentedRun], nextCursor: null }), true);
	assert.equal(isRunPage([documentedRun]), false);
	assert.equal(isRunPage({ items: [{ ...documentedRun, areaName: undefined }], nextCursor: null }), false);
	assert.equal(isRunPage({ items: [documentedRun] }), false);
	assert.equal(isRunDetail({ ...documentedRun, steps: [{}] }), false);
});

test('brings a list entry up to date without losing what only the list serves', () => {
	const { areaId, areaName, branch, durationMs, ...detail } = documentedRun;
	const entry = { ...documentedRun, status: 'running', finishedAt: null, durationMs: null };

	assert.equal(isRunDetail(detail), true);
	assert.deepEqual(mergeRun(entry, detail), { ...detail, areaId, areaName, branch, durationMs });
	assert.equal(mergeRun(documentedRun, { ...detail, finishedAt: null }).durationMs, null);
});

test('every message the Logs page uses exists in both dictionaries', () => {
	const source = (path) => readFileSync(new URL(path, import.meta.url), 'utf8');
	const files = [
		'../src/routes/logs/+page.svelte',
		...readdirSync(new URL('../src/lib/runs/', import.meta.url)).map(
			(name) => `../src/lib/runs/${name}`
		)
	];
	const used = files.flatMap((file) =>
		[...source(file).matchAll(/\bm\.([a-z_]+)/g)].map((match) => match[1])
	);

	assert.ok(used.includes('logs_title'));
	for (const locale of ['en', 'fr']) {
		const dictionary = JSON.parse(source(`../messages/${locale}.json`));
		assert.deepEqual(
			used.filter((key) => !(key in dictionary)),
			[],
			locale
		);
		// And none is left over.
		assert.deepEqual(
			Object.keys(dictionary).filter((key) => key.startsWith('logs_') && !used.includes(key)),
			[],
			locale
		);
	}
});

// Pure helpers of the Logs page: no Svelte, no network, so `node --test` can load them.

// GET /runs takes one status at a time, so a filter that covers several is read as several lists.
// null is the list without a status.
export const FILTER_STATUSES = {
	all: [null],
	succeeded: ['succeeded'],
	failed: ['failed', 'dead_letter'],
	running: ['running', 'queued', 'waiting_retry']
};

/** The query string of GET /runs, without the parameters that are not set. */
export function runsQuery({ areaId, status, limit, cursor } = {}) {
	const query = new URLSearchParams();
	for (const [name, value] of Object.entries({ areaId, status, limit, cursor })) {
		if (value !== undefined && value !== null && value !== '') query.set(name, String(value));
	}
	const text = query.toString();
	return text ? `?${text}` : '';
}

/** Where the reading of a filter starts: one stream per status, nothing read yet. */
export function startPaging(filter) {
	return FILTER_STATUSES[filter].map((status) => ({
		status,
		cursor: null,
		done: false,
		buffer: []
	}));
}

// Newest first, then by id, like the API.
function isNewer(run, other) {
	const difference = Date.parse(run.createdAt) - Date.parse(other.createdAt);
	return difference === 0 ? run.id > other.id : difference > 0;
}

/**
 * Reads the next `size` runs of a filter, newest first over all its statuses.
 * `fetchPage({ status, cursor, limit })` answers `{ items, nextCursor }`. The paging given is left
 * untouched, so a call that failed can be repeated with it.
 */
export async function readRuns(paging, fetchPage, size) {
	let streams = paging.map((stream) => ({ ...stream, buffer: [...stream.buffer] }));
	const items = [];

	while (items.length < size) {
		// The newest run is only known once every unfinished stream has one to compare.
		streams = await Promise.all(
			streams.map(async (stream) => {
				if (stream.buffer.length || stream.done) return stream;
				const page = await fetchPage({
					status: stream.status,
					cursor: stream.cursor,
					limit: size
				});
				return {
					...stream,
					cursor: page.nextCursor,
					done: page.nextCursor === null,
					buffer: [...page.items]
				};
			})
		);

		const filled = streams.filter((stream) => stream.buffer.length);
		if (!filled.length) break;
		const newest = filled.reduce((best, stream) =>
			isNewer(stream.buffer[0], best.buffer[0]) ? stream : best
		);
		items.push(newest.buffer.shift());
	}

	return {
		items,
		paging: streams,
		hasMore: streams.some((stream) => stream.buffer.length > 0 || !stream.done)
	};
}

/** Adds a page to the list. A run that changed status between two reads can come twice: it is kept once. */
export function appendRuns(runs, items) {
	const byId = new Map(runs.map((run) => [run.id, run]));
	for (const run of items) byId.set(run.id, run);
	return [...byId.values()];
}

/** A duration in milliseconds as a short text: 850 ms, 1.3 s, 2 min 5 s, 1 h 4 min. */
export function formatDuration(ms, locale = 'en') {
	if (!Number.isFinite(ms) || ms < 0) return '';
	if (ms < 1000) return `${Math.round(ms)} ms`;
	if (ms < 10_000) {
		const seconds = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(ms / 1000);
		return `${seconds} s`;
	}

	const total = Math.round(ms / 1000);
	if (total < 60) return `${total} s`;
	const minutes = Math.floor(total / 60);
	if (minutes < 60) return total % 60 ? `${minutes} min ${total % 60} s` : `${minutes} min`;
	const hours = Math.floor(minutes / 60);
	return minutes % 60 ? `${hours} h ${minutes % 60} min` : `${hours} h`;
}

/** A date of the API in UTC, like the run history of the automations page, with the seconds. */
export function formatDate(value, locale) {
	return new Intl.DateTimeFormat(locale, {
		dateStyle: 'medium',
		timeStyle: 'medium',
		timeZone: 'UTC'
	}).format(new Date(value));
}

/** The error of a run in one line: the step that failed, if any, and the code. Empty without error. */
export function errorSummary(run) {
	const step = run.steps.find((item) => item.status === 'failed');
	return [step?.nodeId, run.errorCode ?? step?.errorCode].filter(Boolean).join(' · ');
}

/**
 * An entry of GET /runs brought up to date with GET /areas/{id}/runs/{runId}. That route serves neither
 * the name, the branch nor the duration, so a run that ended in between gets its duration from the same
 * two dates the API uses.
 */
export function mergeRun(run, detail) {
	let { durationMs } = run;
	if (detail.finishedAt === null) {
		durationMs = null;
	} else if (detail.finishedAt !== run.finishedAt) {
		durationMs = Math.max(0, Date.parse(detail.finishedAt) - Date.parse(detail.createdAt));
	}
	return { ...run, ...detail, durationMs };
}

const isText = (value) => typeof value === 'string';
const isTextOrNull = (value) => value === null || isText(value);
const isDate = (value) => isText(value) && Number.isFinite(Date.parse(value));
const isDateOrNull = (value) => value === null || isDate(value);

function isRunStep(step) {
	return Boolean(
		step &&
			isText(step.nodeId) &&
			isText(step.nodeType) &&
			isText(step.status) &&
			Number.isInteger(step.attempts) &&
			isTextOrNull(step.errorCode) &&
			isTextOrNull(step.errorMessage)
	);
}

/** Whether a body is the answer of GET /areas/{id}/runs/{runId}. */
export function isRunDetail(run) {
	return Boolean(
		run &&
			isText(run.id) &&
			isText(run.status) &&
			isText(run.eventKey) &&
			isDate(run.createdAt) &&
			isDateOrNull(run.nextAttemptAt) &&
			isDateOrNull(run.finishedAt) &&
			isTextOrNull(run.errorCode) &&
			Array.isArray(run.steps) &&
			run.steps.every(isRunStep)
	);
}

/** Whether a body is the answer of GET /runs. */
export function isRunPage(page) {
	return Boolean(
		page &&
			isTextOrNull(page.nextCursor) &&
			Array.isArray(page.items) &&
			page.items.every(
				(run) =>
					isRunDetail(run) &&
					isText(run.areaId) &&
					isText(run.areaName) &&
					isTextOrNull(run.branch) &&
					(run.durationMs === null || Number.isFinite(run.durationMs))
			)
	);
}

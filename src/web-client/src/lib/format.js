import { locale } from '#lib/state/locale.svelte.js';

// Shared formatters so every page shows dates and durations the same way.

function toDate(value) {
	if (value == null || value === '') return null;
	const date = value instanceof Date ? value : new Date(value);
	return Number.isNaN(date.getTime()) ? null : date;
}

const UNITS = [
	['year', 365 * 24 * 3600],
	['month', 30 * 24 * 3600],
	['week', 7 * 24 * 3600],
	['day', 24 * 3600],
	['hour', 3600],
	['minute', 60],
	['second', 1]
];

/** "il y a 5 min" / "5 minutes ago"; '' for a missing date. */
export function formatRelative(value, now = Date.now()) {
	const date = toDate(value);
	if (!date) return '';
	const seconds = Math.round((date.getTime() - now) / 1000);
	const formatter = new Intl.RelativeTimeFormat(locale.tag, { numeric: 'auto', style: 'short' });
	if (Math.abs(seconds) < 45) return formatter.format(0, 'second');
	for (const [unit, size] of UNITS) {
		if (Math.abs(seconds) >= size || unit === 'second') return formatter.format(Math.round(seconds / size), unit);
	}
	return '';
}

/** "14 déc. 2026, 18:42" */
export function formatDateTime(value, options = {}) {
	const date = toDate(value);
	if (!date) return '';
	return new Intl.DateTimeFormat(locale.tag, { dateStyle: 'medium', timeStyle: 'short', ...options }).format(date);
}

/** "14 déc." */
export function formatDay(value) {
	const date = toDate(value);
	if (!date) return '';
	return new Intl.DateTimeFormat(locale.tag, { day: 'numeric', month: 'short' }).format(date);
}

/** "18:42:07" */
export function formatTime(value) {
	const date = toDate(value);
	if (!date) return '';
	return new Intl.DateTimeFormat(locale.tag, { timeStyle: 'medium' }).format(date);
}

/** Duration between two dates (or a number of ms): "820 ms", "4.2 s", "3 min 05 s". */
export function formatDuration(startOrMs, end) {
	let ms;
	if (typeof startOrMs === 'number' && end === undefined) ms = startOrMs;
	else {
		const start = toDate(startOrMs);
		const finish = toDate(end);
		if (!start || !finish) return '';
		ms = finish.getTime() - start.getTime();
	}
	if (!Number.isFinite(ms) || ms < 0) return '';
	if (ms < 1000) return `${Math.round(ms)} ms`;
	if (ms < 60_000) return `${new Intl.NumberFormat(locale.tag, { maximumFractionDigits: 1 }).format(ms / 1000)} s`;
	const minutes = Math.floor(ms / 60_000);
	const seconds = Math.round((ms % 60_000) / 1000);
	return `${minutes} min ${String(seconds).padStart(2, '0')} s`;
}

export function formatNumber(value, options) {
	return new Intl.NumberFormat(locale.tag, options).format(value ?? 0);
}

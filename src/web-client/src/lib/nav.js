import { localizeHref, strategy } from '#lib/paraglide/runtime.js';

// The locale is carried by a cookie (Paraglide strategy cookie → globalVariable → baseLocale),
// so URLs are not prefixed today. Always build internal links with href() so that switching
// to the "url" strategy later only changes this file.
const LOCALIZED_URLS = strategy.includes('url');

/** Internal link: href('/workflows'), href(`/workflows/${id}/edit`). */
export function href(path) {
	return LOCALIZED_URLS ? localizeHref(path) : path;
}

/** Returns `value` if it is a same-origin path ("/x", not "//x"), else `fallback`. */
export function safeNext(value, fallback = '/dashboard') {
	if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\')) {
		return fallback;
	}
	return value;
}

/** The login page, coming back to `next` after sign-in. */
export function loginHref(next) {
	const target = href('/login');
	return next && next !== '/' ? `${target}?next=${encodeURIComponent(next)}` : target;
}

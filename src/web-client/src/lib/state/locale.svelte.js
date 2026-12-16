import { browser } from '$app/env';
import { getLocale, getTextDirection, locales, setLocale } from '#lib/paraglide/runtime.js';

// The current UI language. Changing it re-renders the app (the root layout keys on it),
// so components re-read their messages. Unsaved component state is lost: persist drafts first.
class LocaleState {
	#current = $state(browser ? getLocale() : '');
	all = locales;

	/** On the server this is the request's locale; in the browser it is reactive. */
	get current() {
		return browser ? this.#current : getLocale();
	}

	/** @param {string} next */
	async set(next) {
		if (next === this.#current || !locales.includes(next)) return;
		await setLocale(next, { reload: false });
		this.#current = next;
		document.documentElement.lang = next;
		document.documentElement.dir = getTextDirection(next);
	}

	/** BCP 47 tag for Intl formatters. */
	get tag() {
		return this.current === 'en' ? 'en-GB' : 'fr-FR';
	}
}

export const locale = new LocaleState();

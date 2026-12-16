// Theme preference: 'light' | 'dark' | 'system'. The resolved theme is written to
// <html data-theme>; app.html applies the stored one before the first paint.
const STORAGE_KEY = 'area:theme';

function readPreference() {
	try {
		const value = localStorage.getItem(STORAGE_KEY);
		return value === 'light' || value === 'dark' ? value : 'system';
	} catch {
		return 'system';
	}
}

function systemTheme() {
	return window.matchMedia?.('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
}

class Theme {
	preference = $state('system');
	system = $state('dark');

	get current() {
		return this.preference === 'system' ? this.system : this.preference;
	}

	/** Call once in the browser (root layout). */
	init() {
		this.preference = readPreference();
		this.system = systemTheme();
		const query = window.matchMedia?.('(prefers-color-scheme: light)');
		query?.addEventListener('change', (event) => {
			this.system = event.matches ? 'light' : 'dark';
			this.#apply();
		});
		this.#apply();
	}

	/** @param {'light'|'dark'|'system'} preference */
	set(preference) {
		this.preference = preference;
		try {
			if (preference === 'system') localStorage.removeItem(STORAGE_KEY);
			else localStorage.setItem(STORAGE_KEY, preference);
		} catch {
			// Storage disabled: the choice lasts for this page only.
		}
		this.#apply();
	}

	toggle() {
		this.set(this.current === 'dark' ? 'light' : 'dark');
	}

	#apply() {
		document.documentElement.dataset.theme = this.current;
	}
}

export const theme = new Theme();

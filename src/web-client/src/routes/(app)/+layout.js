import { redirect } from '@sveltejs/kit';
import { loginHref } from '#lib/nav.js';
import { session } from '#lib/state/session.svelte.js';

// The app is a client-side shell: the token lives in the browser.
export const ssr = false;

export async function load({ url }) {
	if (session.isAuthenticated) await session.load();
	// load() clears the token on a 401, so check again.
	if (!session.isAuthenticated) redirect(307, loginHref(url.pathname + url.search));
	return {};
}

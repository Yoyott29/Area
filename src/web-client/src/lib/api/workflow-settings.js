// The settings of one automation: plain functions, so the node suite can exercise them.

export const MIN_ATTEMPTS = 1; // 1 means no retry
export const MAX_ATTEMPTS = 6;
// Used when retry is switched on and no earlier count is known. The contract names no default.
export const DEFAULT_RETRY_ATTEMPTS = 3;

/**
 * The two settings of an area as the API returned it, or null when one is present and invalid.
 * Absence is a value here, because the server says so on the response record: `retryMaxAttempts`
 * is omitted while the automation follows the server's own retry setting, and `notifyOnFailure` is
 * omitted while it is off. So an absent count is `null` -- the client does not know it, and the page
 * says the setting comes from the server -- and an absent flag means off.
 */
export function readSettings(area) {
	const { retryMaxAttempts, notifyOnFailure } = area ?? {};
	if (retryMaxAttempts !== undefined && retryMaxAttempts !== null) {
		if (
			!Number.isInteger(retryMaxAttempts) ||
			retryMaxAttempts < MIN_ATTEMPTS ||
			retryMaxAttempts > MAX_ATTEMPTS
		) {
			return null;
		}
	}
	if (notifyOnFailure !== undefined && typeof notifyOnFailure !== 'boolean') {
		return null;
	}
	return { retryMaxAttempts: retryMaxAttempts ?? null, notifyOnFailure: notifyOnFailure ?? false };
}

export function readHookUrl(area) {
	return typeof area?.hookUrl === 'string' ? area.hookUrl : '';
}

/** The attempt count to restore the next time retry is switched on. */
export function rememberAttempts(current, previous = DEFAULT_RETRY_ATTEMPTS) {
	return current > MIN_ATTEMPTS ? current : previous;
}

export function retryChange(on, remembered = DEFAULT_RETRY_ATTEMPTS) {
	return { retryMaxAttempts: on ? remembered : MIN_ATTEMPTS };
}

/**
 * Sends one change, then reads the area back. A server that ignores an unknown field still answers
 * 200 to the patch, so only the value read back proves that it was saved.
 */
export async function saveSettings(id, change, { patch, load }) {
	await patch(id, change);
	const settings = readSettings(await load(id));
	if (!settings || Object.entries(change).some(([key, value]) => settings[key] !== value)) {
		throw new Error('The server did not keep the setting');
	}
	return settings;
}

/**
 * Copies through the clipboard API. It is absent or rejects outside a secure context: the text is
 * then selected so that the person can copy it from the keyboard.
 */
export async function copyText(text, clipboard, select) {
	try {
		await clipboard.writeText(text);
		return 'copied';
	} catch {
		select();
		return 'manual';
	}
}

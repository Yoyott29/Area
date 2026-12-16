import { clearAccessToken, getAccessToken, getCurrentUser, onTokenChange } from '#lib/api/auth.js';

/**
 * The signed-in user. `isAuthenticated` follows the stored token (it turns false on any 401);
 * `user` ({ id, email, ... } from GET /me) is filled by `load()` or by the login form.
 */
class Session {
	token = $state(getAccessToken());
	user = $state.raw(null);
	/** 'idle' | 'loading' | 'ready' | 'error' */
	status = $state('idle');
	error = $state.raw(null);

	#loading = null;

	constructor() {
		onTokenChange((token) => {
			this.token = token;
			if (!token) {
				this.user = null;
				this.status = 'idle';
			}
		});
	}

	get isAuthenticated() {
		return Boolean(this.token);
	}

	/** Loads GET /me once per token (pass `force` to reload). Never throws. */
	load(force = false) {
		if (!this.token) return Promise.resolve(null);
		if (this.#loading) return this.#loading;
		if (this.user && !force) return Promise.resolve(this.user);

		this.status = 'loading';
		this.#loading = getCurrentUser()
			.then((result) => {
				if (result.response.ok) {
					this.user = result.data;
					this.status = 'ready';
					this.error = null;
				} else {
					this.status = 'error';
					this.error = result.response.status;
				}
				return this.user;
			})
			.catch((error) => {
				// API down: keep the token, the pages show their own error state.
				this.status = 'error';
				this.error = error;
				return null;
			})
			.finally(() => {
				this.#loading = null;
			});
		return this.#loading;
	}

	setUser(user) {
		this.user = user ?? null;
		this.status = user ? 'ready' : this.status;
	}

	logout() {
		clearAccessToken();
	}
}

export const session = new Session();

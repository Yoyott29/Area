<script>
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { finishProviderLogin } from '#lib/api/auth.js';
	import AppHeader from '#lib/components/AppHeader.svelte';

	let errorMessage = $state('');

	// The API puts the result in the fragment (#code=…&state=… or #error=…), which no server ever sees.
	const ERRORS = {
		access_denied: () => m.oidc_error_access_denied(),
		account_exists: () => m.oidc_error_account_exists(),
		no_email: () => m.oidc_error_no_email(),
		invalid_callback: () => m.oidc_error_expired(),
		invalid_grant: () => m.oidc_error_expired()
	};

	onMount(async () => {
		const values = new URLSearchParams(window.location.hash.slice(1));

		const error = values.get('error');
		if (error) {
			errorMessage = (ERRORS[error] ?? (() => m.oidc_error_provider()))();
			return;
		}
		const code = values.get('code');
		const state = values.get('state');
		if (!code || !state) {
			errorMessage = m.oidc_error_expired();
			return;
		}

		try {
			const result = await finishProviderLogin(code, state);
			if (result.stateMismatch || !result.response?.ok) {
				errorMessage = m.oidc_error_expired();
				return;
			}
			// Replaces this history entry, so the one-time code does not stay in the history.
			await goto('/', { replaceState: true });
		} catch (failure) {
			console.error('Unable to finish the provider sign-in', failure);
			errorMessage = m.auth_network_error();
		}
	});
</script>

<svelte:head>
	<title>{m.login_title()} — AREA</title>
</svelte:head>

<AppHeader />
<main>
	<section class="callback-panel" aria-labelledby="callback-title">
		<h1 id="callback-title">{m.login_title()}</h1>
		{#if errorMessage}
			<p class="error" role="alert">{errorMessage}</p>
			<p><a href="/login">{m.oidc_back_to_login()}</a></p>
		{:else}
			<p role="status" aria-live="polite">{m.oidc_finishing()}</p>
		{/if}
	</section>
</main>

<style>
	.callback-panel {
		width: min(100% - 2rem, 32rem);
		margin: clamp(2rem, 8vw, 5rem) auto;
		padding: clamp(1.25rem, 5vw, 2rem);
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
		color: #d8e4de;
	}

	h1 {
		margin: 0 0 1rem;
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: clamp(1.6rem, 6vw, 2.2rem);
	}

	.error {
		color: #ff9a8b;
	}

	a {
		color: #ffb17e;
	}

	a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}
</style>

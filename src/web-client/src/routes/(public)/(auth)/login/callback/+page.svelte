<script>
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { finishProviderLogin, takeLoginNext } from '#lib/api/auth.js';
	import { href, safeNext } from '#lib/nav.js';
	import { session } from '#lib/state/session.svelte.js';
	import { Button, Spinner } from '#lib/ui';

	let errorMessage = $state('');

	// The API puts the result in the fragment (#code=…&state=… or #error=…), which no server ever sees.
	const ERRORS = {
		access_denied: () => m.auth_oidc_error_access_denied(),
		account_exists: () => m.auth_oidc_error_account_exists(),
		no_email: () => m.auth_oidc_error_no_email(),
		invalid_callback: () => m.auth_oidc_error_expired(),
		invalid_grant: () => m.auth_oidc_error_expired()
	};

	onMount(async () => {
		const values = new URLSearchParams(window.location.hash.slice(1));

		const error = values.get('error');
		if (error) {
			errorMessage = (ERRORS[error] ?? (() => m.auth_oidc_error_provider()))();
			return;
		}
		const code = values.get('code');
		const state = values.get('state');
		if (!code || !state) {
			errorMessage = m.auth_oidc_error_expired();
			return;
		}

		try {
			const result = await finishProviderLogin(code, state);
			if (result.stateMismatch || !result.response?.ok) {
				errorMessage = m.auth_oidc_error_expired();
				return;
			}
			session.setUser(result.user);
			// Replaces this history entry, so the one-time code does not stay in the history.
			await goto(safeNext(takeLoginNext()), { replaceState: true });
		} catch (failure) {
			console.error('Unable to finish the provider sign-in', failure);
			errorMessage = m.auth_network_error();
		}
	});
</script>

<svelte:head>
	<title>{m.auth_login_title()} · AREA</title>
</svelte:head>

<section class="callback" aria-labelledby="callback-title">
	<h1 id="callback-title">{m.auth_login_title()}</h1>
	{#if errorMessage}
		<p class="error" role="alert">{errorMessage}</p>
		<Button href={href('/login')} variant="primary" icon="arrow-left">{m.auth_oidc_back_to_login()}</Button>
	{:else}
		<p role="status" class="status"><Spinner size={16} /> {m.auth_oidc_finishing()}</p>
	{/if}
</section>

<style>
	.callback {
		display: flex;
		flex-direction: column;
		align-items: flex-start;
		gap: var(--space-4);
		width: min(100%, 400px);
	}
	h1 {
		margin: 0;
		font-size: 1.75rem;
		letter-spacing: var(--tracking-tight);
	}
	.status {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		margin: 0;
		color: var(--text-2);
	}
	.error {
		margin: 0;
		padding: var(--space-2) var(--space-3);
		border: 1px solid var(--danger-line);
		border-radius: var(--radius);
		background: var(--danger-soft);
		color: var(--danger);
	}
</style>

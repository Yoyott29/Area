<script>
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import {
		AuthConfigurationError,
		AuthNetworkError,
		AuthResponseError,
		loginWithPassword,
		registerWithPassword
	} from '#lib/api/auth.js';
	import { describeValidationErrors } from '#lib/api/validation-messages.js';
	import ProviderLogin from './ProviderLogin.svelte';

	let { mode } = $props();
	let email = $state('');
	let password = $state('');
	let submitting = $state(false);
	let errorMessage = $state('');
	let successMessage = $state('');

	const isRegister = $derived(mode === 'register');

	async function submit(event) {
		event.preventDefault();
		submitting = true;
		errorMessage = '';
		successMessage = '';

		try {
			const result = isRegister
				? await registerWithPassword(email.trim(), password)
				: await loginWithPassword(email.trim(), password);

			if (!result.response.ok) {
				const status = result.response?.status;
				if (status === 401) {
					errorMessage = m.auth_invalid_credentials();
				} else if (status === 409) {
					errorMessage = m.auth_email_exists();
				} else if (status === 400) {
					const details = describeValidationErrors(result.error, (key, values) => m[key](values));
					errorMessage = details.length ? details.join(' ') : m.auth_invalid_input();
				} else if (!result.response) {
					errorMessage = m.auth_network_error();
				} else {
					errorMessage = m.auth_server_error({ status });
				}
				return;
			}

			if (isRegister) {
				successMessage = m.auth_register_accepted();
			} else {
				await goto('/');
			}
		} catch (error) {
			if (error instanceof AuthNetworkError) {
				console.error('Authentication request failed', error);
				errorMessage = m.auth_network_error();
			} else if (error instanceof AuthConfigurationError) {
				console.error('Authentication API URL is not configured', error);
				errorMessage = m.auth_configuration_error();
			} else if (error instanceof AuthResponseError) {
				console.error('Authentication server returned an invalid response', error);
				errorMessage = m.auth_unexpected_error();
			} else {
				console.error('Authentication request failed unexpectedly', error);
				errorMessage = m.auth_unexpected_error();
			}
		} finally {
			submitting = false;
		}
	}
</script>

<section class="auth-panel" aria-labelledby="auth-title">
	<h1 id="auth-title">{isRegister ? m.register_title() : m.login_title()}</h1>
	{#if isRegister}
		<p class="notice">{m.auth_password_hint()}</p>
	{/if}

	<ProviderLogin />

	<form method="post" onsubmit={submit}>
		<label for="auth-email">{m.auth_email_label()}</label>
		<input
			id="auth-email"
			name="email"
			type="email"
			autocomplete="email"
			bind:value={email}
			required
			disabled={submitting}
		/>

		<label for="auth-password">{m.auth_password_label()}</label>
		<input
			id="auth-password"
			name="password"
			type="password"
			autocomplete={isRegister ? 'new-password' : 'current-password'}
			minlength={isRegister ? 8 : undefined}
			maxlength="128"
			bind:value={password}
			required
			disabled={submitting}
		/>

		{#if errorMessage}
			<p class="error" role="alert">{errorMessage}</p>
		{/if}

		{#if successMessage}
			<p class="success" role="status" aria-live="polite">{successMessage}</p>
			<p>
				<a href={isRegister ? '/login' : '/builder'}>
					{isRegister ? m.login_link() : m.builder_link()}
				</a>
			</p>
		{/if}

		<button type="submit" disabled={submitting}>
			{submitting
				? m.auth_submitting()
				: isRegister
					? m.register_submit()
					: m.login_submit()}
		</button>
	</form>

	<p class="switch-link">
		{#if isRegister}
			{m.auth_have_account()} <a href="/login">{m.login_link()}</a>
		{:else}
			{m.auth_need_account()} <a href="/register">{m.register_link()}</a>
		{/if}
	</p>
</section>

<style>
	.auth-panel {
		width: min(100% - 2rem, 32rem);
		margin: clamp(2rem, 8vw, 5rem) auto;
		padding: clamp(1.25rem, 5vw, 2rem);
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	h1 {
		margin: 0 0 1.5rem;
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: clamp(1.6rem, 6vw, 2.2rem);
	}

	form {
		display: grid;
		gap: 0.75rem;
	}

	label {
		margin-top: 0.5rem;
		color: #d8e4de;
		font-weight: 600;
	}

	input {
		width: 100%;
		min-height: 2.75rem;
		padding: 0.65rem 0.75rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #0d1210;
		color: #f3f7f5;
		font: inherit;
	}

	input:focus-visible,
	button:focus-visible,
	a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	button {
		min-height: 2.75rem;
		margin-top: 0.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #ff8a3d;
		border-radius: 0.5rem;
		background: #ff8a3d;
		color: #0d1210;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	button:disabled {
		cursor: wait;
		opacity: 0.7;
	}

	.notice,
	.switch-link {
		color: #aab9b1;
		line-height: 1.6;
	}

	.notice {
		padding: 0.75rem;
		border-left: 3px solid #ffb17e;
		background: #18211d;
	}

	.error {
		color: #ff9a8b;
	}

	.success {
		color: #9de0b5;
	}

	a {
		color: #ffb17e;
	}
</style>

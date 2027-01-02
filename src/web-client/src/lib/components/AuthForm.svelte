<script>
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import {
		AuthConfigurationError,
		AuthNetworkError,
		AuthResponseError,
		loginWithPassword,
		registerWithPassword,
		resendConfirmation
	} from '#lib/api/auth.js';
	import { describeAuthRefusal, describeValidationErrors } from '#lib/api/validation-messages.js';
	import ProviderLogin from './ProviderLogin.svelte';

	let { mode, confirmed = null } = $props();
	let email = $state('');
	let password = $state('');
	let submitting = $state(false);
	let errorMessage = $state('');
	let registeredEmail = $state('');
	let resendEmail = $state('');
	let resending = $state(false);
	let resendMessage = $state('');
	let resendError = $state('');

	const isRegister = $derived(mode === 'register');

	async function submit(event) {
		event.preventDefault();
		submitting = true;
		errorMessage = '';

		try {
			const result = isRegister
				? await registerWithPassword(email.trim(), password)
				: await loginWithPassword(email.trim(), password);

			if (!result.response.ok) {
				errorMessage = describeFailure(result);
				return;
			}

			if (isRegister) {
				registeredEmail = email.trim();
				password = '';
			} else {
				await goto('/');
			}
		} catch (error) {
			errorMessage = describeException(error);
		} finally {
			submitting = false;
		}
	}

	function describeFailure(result) {
		const status = result.response.status;
		const refusal = describeAuthRefusal(result);
		if (refusal) return m[refusal.key](refusal.values);
		if (status === 401) return m.auth_invalid_credentials();
		if (status === 409) return m.auth_email_exists();
		if (status === 400) {
			const details = describeValidationErrors(result.error, (key, values) => m[key](values));
			return details.length ? details.join(' ') : m.auth_invalid_input();
		}
		return m.auth_server_error({ status });
	}

	function describeException(error) {
		if (error instanceof AuthNetworkError) {
			console.error('Authentication request failed', error);
			return m.auth_network_error();
		}
		if (error instanceof AuthConfigurationError) {
			console.error('Authentication API URL is not configured', error);
			return m.auth_configuration_error();
		}
		if (error instanceof AuthResponseError) {
			console.error('Authentication server returned an invalid response', error);
		} else {
			console.error('Authentication request failed unexpectedly', error);
		}
		return m.auth_unexpected_error();
	}

	async function resend(event) {
		event.preventDefault();
		const address = registeredEmail || resendEmail.trim();
		resending = true;
		resendMessage = '';
		resendError = '';

		try {
			const result = await resendConfirmation(address);
			if (result.response.ok) {
				resendMessage = m.auth_resend_accepted({ email: address });
			} else {
				resendError = describeFailure(result);
			}
		} catch (error) {
			resendError = describeException(error);
		} finally {
			resending = false;
		}
	}
</script>

{#snippet resendOutcome()}
	{#if resendError}
		<p class="error" role="alert">{resendError}</p>
	{/if}
	<p class="success" role="status">{resendMessage}</p>
{/snippet}

<section class="auth-panel" aria-labelledby="auth-title">
	<h1 id="auth-title">
		{registeredEmail
			? m.auth_check_mail_title()
			: isRegister
				? m.register_title()
				: m.login_title()}
	</h1>

	{#if registeredEmail}
		<p class="notice">{m.auth_check_mail({ email: registeredEmail })}</p>
		<form method="post" onsubmit={resend}>
			{@render resendOutcome()}
			<button type="submit" disabled={resending}>
				{resending ? m.auth_submitting() : m.auth_resend_submit()}
			</button>
		</form>
		<p class="switch-link"><a href="/login">{m.login_link()}</a></p>
	{:else}
		{#if confirmed === true}
			<p class="success" role="status">{m.auth_confirmed()}</p>
		{:else if confirmed === false}
			<p class="notice">{m.auth_confirm_link_invalid()}</p>
			<form class="resend" method="post" onsubmit={resend}>
				<label for="resend-email">{m.auth_email_label()}</label>
				<input
					id="resend-email"
					name="email"
					type="email"
					autocomplete="email"
					bind:value={resendEmail}
					required
					disabled={resending}
				/>
				{@render resendOutcome()}
				<button type="submit" disabled={resending}>
					{resending ? m.auth_submitting() : m.auth_resend_submit()}
				</button>
			</form>
		{/if}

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
	{/if}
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

	.resend {
		margin-bottom: 2rem;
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

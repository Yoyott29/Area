<script>
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import {
		AuthConfigurationError,
		AuthNetworkError,
		loginWithPassword,
		registerWithPassword
	} from '#lib/api/auth.js';
	import { href, safeNext } from '#lib/nav.js';
	import { session } from '#lib/state/session.svelte.js';
	import { Button, Field, IconButton, Input } from '#lib/ui';
	import ProviderLogin from './ProviderLogin.svelte';

	/** @type {{ mode: 'login'|'register' }} */
	let { mode } = $props();

	let email = $state('');
	let password = $state('');
	let reveal = $state(false);
	let submitting = $state(false);
	let errorMessage = $state('');
	let successMessage = $state(false);

	const isRegister = $derived(mode === 'register');
	const rawNext = $derived(page.url.searchParams.get('next'));
	const next = $derived(rawNext ? safeNext(rawNext) : '');
	const withNext = (path) => (next ? `${href(path)}?next=${encodeURIComponent(next)}` : href(path));

	// Already signed in: skip the form.
	$effect(() => {
		if (session.isAuthenticated && !isRegister && !submitting) goto(safeNext(next), { replaceState: true });
	});

	async function submit(event) {
		event.preventDefault();
		submitting = true;
		errorMessage = '';
		successMessage = false;

		try {
			const result = isRegister
				? await registerWithPassword(email.trim(), password)
				: await loginWithPassword(email.trim(), password);

			if (!result.response.ok) {
				const status = result.response.status;
				errorMessage =
					status === 401
						? m.auth_invalid_credentials()
						: status === 409
							? m.auth_email_exists()
							: status === 400
								? m.auth_invalid_input()
								: m.auth_server_error({ status });
				return;
			}

			if (isRegister) {
				// Sign in right away; fall back to the "account created" notice if that fails.
				const login = await loginWithPassword(email.trim(), password);
				if (login.response.ok) {
					session.setUser(login.user);
					await goto(safeNext(next), { replaceState: true });
				} else {
					successMessage = true;
				}
			} else {
				session.setUser(result.user);
				await goto(safeNext(next), { replaceState: true });
			}
		} catch (error) {
			console.error('Authentication request failed', error);
			errorMessage =
				error instanceof AuthNetworkError
					? m.auth_network_error()
					: error instanceof AuthConfigurationError
						? m.auth_configuration_error()
						: m.auth_unexpected_error();
		} finally {
			submitting = false;
		}
	}
</script>

<section class="auth-card" aria-labelledby="auth-title">
	<header>
		<h1 id="auth-title">{isRegister ? m.auth_register_title() : m.auth_login_title()}</h1>
		<p>{isRegister ? m.auth_register_subtitle() : m.auth_login_subtitle()}</p>
	</header>

	{#if page.url.searchParams.get('expired')}
		<p class="notice" role="status">{m.auth_session_expired()}</p>
	{/if}

	<ProviderLogin {next} />

	<form method="post" onsubmit={submit} class="form">
		<Field label={m.auth_email_label()} required>
			<Input
				name="email"
				type="email"
				autocomplete="email"
				placeholder={m.auth_email_placeholder()}
				bind:value={email}
				disabled={submitting}
				size="lg"
			/>
		</Field>

		<Field label={m.auth_password_label()} hint={isRegister ? m.auth_password_hint() : undefined} required>
			<Input
				name="password"
				type={reveal ? 'text' : 'password'}
				autocomplete={isRegister ? 'new-password' : 'current-password'}
				minlength={isRegister ? 8 : undefined}
				maxlength={128}
				bind:value={password}
				disabled={submitting}
				size="lg"
			>
				{#snippet trailing()}
					<IconButton
						icon={reveal ? 'eye-off' : 'eye'}
						label={reveal ? m.common_hide_password() : m.common_show_password()}
						size="sm"
						pressed={reveal}
						tooltip={false}
						onclick={() => (reveal = !reveal)}
					/>
				{/snippet}
			</Input>
		</Field>

		{#if errorMessage}
			<p class="error" role="alert">{errorMessage}</p>
		{/if}

		{#if successMessage}
			<p class="success" role="status">
				{m.auth_register_accepted()}
				<a href={withNext('/login')}>{m.auth_login_link()}</a>
			</p>
		{/if}

		<Button type="submit" variant="primary" size="lg" full loading={submitting}>
			{submitting ? m.auth_submitting() : isRegister ? m.auth_register_submit() : m.auth_login_submit()}
		</Button>
	</form>

	<p class="switch">
		{#if isRegister}
			{m.auth_have_account()} <a href={withNext('/login')}>{m.auth_login_link()}</a>
		{:else}
			{m.auth_need_account()} <a href={withNext('/register')}>{m.auth_register_link()}</a>
		{/if}
	</p>
</section>

<style>
	.auth-card {
		display: flex;
		flex-direction: column;
		gap: var(--space-5);
		width: min(100%, 400px);
	}
	h1 {
		margin: 0;
		font-size: var(--text-3xl);
		font-weight: var(--weight-medium);
		letter-spacing: var(--tracking-tight);
		line-height: var(--leading-tight);
	}
	header p {
		margin: var(--space-2) 0 0;
		color: var(--text-2);
	}
	.form {
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
	}
	.error {
		margin: 0;
		padding: var(--space-2) var(--space-3);
		border: 1px solid var(--danger-line);
		border-radius: var(--radius);
		background: var(--danger-soft);
		color: var(--danger);
		font-size: var(--text-sm);
	}
	.success,
	.notice {
		margin: 0;
		padding: var(--space-2) var(--space-3);
		border: 1px solid var(--success-line);
		border-radius: var(--radius);
		background: var(--success-soft);
		color: var(--success);
		font-size: var(--text-sm);
	}
	.notice {
		border-color: var(--warning-line);
		background: var(--warning-soft);
		color: var(--warning);
	}
	.success a,
	.switch a {
		color: var(--text-1);
		text-decoration: underline;
		text-underline-offset: 3px;
	}
	.switch {
		margin: 0;
		color: var(--text-2);
		font-size: var(--text-sm);
		text-align: center;
	}
</style>

<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { listLoginProviders, startProviderLogin } from '#lib/api/auth.js';

	let providers = $state([]);
	let starting = $state('');
	let errorMessage = $state('');

	onMount(async () => {
		try {
			providers = await listLoginProviders();
		} catch (error) {
			// No provider list: the password form below still works, so the buttons just stay hidden.
			console.error('Unable to load the sign-in providers', error);
		}
	});

	function label(provider) {
		return provider === 'google' ? 'Google' : provider;
	}

	async function signIn(provider) {
		starting = provider;
		errorMessage = '';
		try {
			const result = await startProviderLogin(provider);
			if (!result.authorizationUrl) {
				errorMessage = m.oidc_start_error();
				starting = '';
				return;
			}
			// Leaves the app: the provider sends the browser back to /login/callback.
			window.location.assign(result.authorizationUrl);
		} catch (error) {
			console.error('Unable to start the provider sign-in', error);
			errorMessage = m.oidc_start_error();
			starting = '';
		}
	}
</script>

{#if providers.length}
	<div class="providers" role="group" aria-label={m.oidc_providers_label()}>
		{#each providers as provider (provider)}
			<button type="button" disabled={Boolean(starting)} onclick={() => signIn(provider)}>
				{#if provider === 'google'}
					<!-- Google's standard "G" mark; the button text already names the provider. -->
					<svg class="logo" viewBox="0 0 48 48" aria-hidden="true" focusable="false">
						<path
							fill="#EA4335"
							d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z"
						/>
						<path
							fill="#4285F4"
							d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z"
						/>
						<path
							fill="#FBBC05"
							d="M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z"
						/>
						<path
							fill="#34A853"
							d="M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z"
						/>
					</svg>
				{/if}
				<span>
					{starting === provider
						? m.oidc_redirecting()
						: m.oidc_continue_with({ provider: label(provider) })}
				</span>
			</button>
		{/each}
		{#if errorMessage}
			<p class="error" role="alert">{errorMessage}</p>
		{/if}
	</div>
	<p class="separator"><span>{m.oidc_separator()}</span></p>
{/if}

<style>
	.providers {
		display: grid;
		gap: 0.75rem;
	}

	button {
		display: flex;
		align-items: center;
		justify-content: center;
		gap: 0.75rem;
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #f3f7f5;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.logo {
		flex: none;
		width: 1.25rem;
		height: 1.25rem;
	}

	button:hover:not(:disabled) {
		border-color: #ffb17e;
	}

	button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	button:disabled {
		cursor: wait;
		opacity: 0.7;
	}

	.error {
		margin: 0;
		color: #ff9a8b;
	}

	.separator {
		display: flex;
		align-items: center;
		gap: 0.75rem;
		margin: 1.25rem 0 0.25rem;
		color: #aab9b1;
	}

	.separator::before,
	.separator::after {
		content: '';
		flex: 1;
		border-top: 1px solid #29372f;
	}
</style>

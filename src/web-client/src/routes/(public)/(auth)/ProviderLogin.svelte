<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { listLoginProviders, rememberLoginNext, startProviderLogin } from '#lib/api/auth.js';
	import { Button } from '#lib/ui';

	/** @type {{ next?: string }} */
	let { next = '' } = $props();

	let providers = $state([]);
	let starting = $state('');
	let errorMessage = $state('');

	onMount(async () => {
		try {
			providers = await listLoginProviders();
		} catch (error) {
			// No provider list: the password form still works, so the buttons stay hidden.
			console.error('Unable to load the sign-in providers', error);
		}
	});

	const label = (provider) => (provider === 'google' ? 'Google' : provider);

	async function signIn(provider) {
		starting = provider;
		errorMessage = '';
		try {
			const result = await startProviderLogin(provider);
			if (!result.authorizationUrl) {
				errorMessage = m.auth_oidc_start_error();
				starting = '';
				return;
			}
			rememberLoginNext(next);
			// Leaves the app: the provider sends the browser back to /login/callback.
			window.location.assign(result.authorizationUrl);
		} catch (error) {
			console.error('Unable to start the provider sign-in', error);
			errorMessage = m.auth_oidc_start_error();
			starting = '';
		}
	}
</script>

{#if providers.length}
	<div class="providers" role="group" aria-label={m.auth_oidc_providers_label()}>
		{#each providers as provider (provider)}
			<Button full size="lg" loading={starting === provider} disabled={Boolean(starting)} onclick={() => signIn(provider)}>
				{#snippet icon()}
					{#if provider === 'google'}
						<svg viewBox="0 0 48 48" width="18" height="18" aria-hidden="true" focusable="false">
							<path fill="#EA4335" d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z" />
							<path fill="#4285F4" d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z" />
							<path fill="#FBBC05" d="M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z" />
							<path fill="#34A853" d="M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z" />
						</svg>
					{/if}
				{/snippet}
				{starting === provider ? m.auth_oidc_redirecting() : m.auth_oidc_continue_with({ provider: label(provider) })}
			</Button>
		{/each}
		{#if errorMessage}
			<p class="error" role="alert">{errorMessage}</p>
		{/if}
	</div>
	<p class="separator"><span>{m.auth_oidc_separator()}</span></p>
{/if}

<style>
	.providers {
		display: grid;
		gap: var(--space-2);
	}
	.error {
		margin: 0;
		color: var(--danger);
		font-size: var(--text-sm);
	}
	.separator {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		margin: var(--space-5) 0 0;
		color: var(--text-3);
		font-size: var(--text-xs);
	}
	.separator::before,
	.separator::after {
		content: '';
		flex: 1;
		border-top: 1px solid var(--line);
	}
</style>

<script>
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { clearAccessToken, isAuthenticated } from '#lib/api/auth.js';
	import LanguageSwitcher from './LanguageSwitcher.svelte';
	import ColorVisionSimulator from './ColorVisionSimulator.svelte';

	function signOut() {
		clearAccessToken();
		goto('/');
	}
</script>

<header class="app-header">
	<a class="brand" href="/" aria-label={m.home_link_label()}>AREA</a>
	<div class="header-actions">
		<nav aria-label={m.primary_navigation_label()}>
			{#if $isAuthenticated}
				<a href="/builder">{m.builder_link()}</a>
				<a href="/automations">{m.automations_link()}</a>
				<a href="/services">{m.services_link()}</a>
				<button class="nav-button" type="button" onclick={signOut}>{m.logout_link()}</button>
			{:else}
				<a href="/login">{m.login_link()}</a>
				<a href="/register">{m.register_link()}</a>
			{/if}
		</nav>
		<LanguageSwitcher />
		<ColorVisionSimulator />
	</div>
</header>

<style>
	.app-header {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: 1rem;
		width: min(100% - 2rem, 72rem);
		margin-inline: auto;
		padding-block: 1.25rem;
	}

	.brand {
		color: #f3f7f5;
		font-family: var(--font-display);
		font-size: 1.5rem;
		font-weight: 800;
		letter-spacing: 0.18em;
		text-decoration: none;
	}

	.header-actions,
	nav {
		display: flex;
		align-items: center;
		gap: 1rem;
	}

	nav a,
	nav button {
		color: #d8e4de;
		font-weight: 600;
		text-decoration: none;
	}

	nav button {
		padding: 0;
		border: 0;
		background: transparent;
		font: inherit;
		cursor: pointer;
	}

	nav a:hover,
	nav button:hover {
		color: #ffb17e;
	}

	nav a:focus-visible,
	nav button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	@media (max-width: 44rem) {
		.app-header {
			align-items: flex-start;
			flex-direction: column;
		}

		.header-actions,
		nav {
			align-items: flex-start;
			gap: 0.6rem;
		}

		.header-actions {
			flex-direction: column;
			width: 100%;
		}

		nav {
			flex-wrap: wrap;
			width: 100%;
		}

		nav a,
		nav button {
			font-size: 0.9rem;
		}
	}
</style>

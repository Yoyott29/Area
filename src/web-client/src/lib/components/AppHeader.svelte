<script>
	import { m } from '#lib/paraglide/messages.js';
	import LanguageSwitcher from './LanguageSwitcher.svelte';
</script>

<header class="app-header">
	<a class="brand" href="/" aria-label={m.home_link_label()}>AREA</a>
	<div class="header-actions">
		<nav aria-label={m.primary_navigation_label()}>
			<a href="/builder">{m.builder_link()}</a>
			<a href="/login">{m.login_link()}</a>
			<a href="/register">{m.register_link()}</a>
		</nav>
		<LanguageSwitcher />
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

	nav a {
		color: #d8e4de;
		font-weight: 600;
		text-decoration: none;
	}

	nav a:hover {
		color: #ffb17e;
	}

	nav a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	@media (max-width: 32rem) {
		.header-actions,
		nav {
			gap: 0.6rem;
		}

		nav a {
			font-size: 0.9rem;
		}
	}
</style>

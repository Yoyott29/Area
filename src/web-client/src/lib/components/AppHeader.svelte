<script>
	import { m } from '#lib/paraglide/messages.js';
	import LanguageSwitcher from './LanguageSwitcher.svelte';
</script>

<header class="app-header">
	<a class="brand" href="/" aria-label={m.home_link_label()}>AREA</a>
	<LanguageSwitcher />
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
</style>

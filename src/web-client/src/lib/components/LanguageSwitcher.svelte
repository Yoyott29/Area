<script>
	import { m } from '#lib/paraglide/messages.js';
	import { getLocale, locales, setLocale } from '#lib/paraglide/runtime.js';
	import ActionButton from './ActionButton.svelte';
</script>

<div class="language-switcher" role="group" aria-label={m.language_switcher_label()}>
	{#each locales as locale (locale)}
		<ActionButton
			ariaLabel={m.select_language({ language: locale === 'fr' ? 'français' : 'English' })}
			pressed={getLocale() === locale}
			onclick={() => setLocale(locale)}
		>
			{locale.toUpperCase()}
		</ActionButton>
	{/each}
</div>

<style>
	.language-switcher {
		display: flex;
		gap: 0.5rem;
	}
</style>

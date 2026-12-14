<script>
	import { getContext } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { getLocale, locales } from '#lib/paraglide/runtime.js';
	import ActionButton from './ActionButton.svelte';

	const changeLocale = getContext('area:set-locale');
</script>

<div class="language-switcher" role="group" aria-label={m.language_switcher_label()}>
	{#each locales as locale (locale)}
		<ActionButton
			ariaLabel={m.select_language({ language: locale === 'fr' ? 'français' : 'English' })}
			pressed={getLocale() === locale}
			onclick={() => changeLocale(locale)}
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

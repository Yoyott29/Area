<script>
	import { page } from '$app/state';
	import { setContext } from 'svelte';
	import {
		getLocale,
		getTextDirection,
		locales,
		localizeHref,
		setLocale
	} from '#lib/paraglide/runtime.js';
	import favicon from '#lib/assets/favicon.svg';
	import './layout.css';

	let { children } = $props();
	let locale = $state(getLocale());

	setContext('area:set-locale', async (nextLocale) => {
		if (nextLocale === locale) return;

		await setLocale(nextLocale, { reload: false });
		locale = nextLocale;
		document.documentElement.lang = nextLocale;
		document.documentElement.dir = getTextDirection(nextLocale);
	});
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
</svelte:head>

<svg class="color-vision-filter-definitions" aria-hidden="true" focusable="false">
	<defs>
		<filter id="area-protanopia" color-interpolation-filters="sRGB">
			<feColorMatrix
				type="matrix"
				values="0.152286 1.052583 -0.204868 0 0
					0.114503 0.786281 0.099216 0 0
					-0.003882 -0.048116 1.051998 0 0
					0 0 0 1 0"
			/>
		</filter>
		<filter id="area-deuteranopia" color-interpolation-filters="sRGB">
			<feColorMatrix
				type="matrix"
				values="0.367322 0.860646 -0.227968 0 0
					0.280085 0.672501 0.047413 0 0
					-0.011820 0.042940 0.968881 0 0
					0 0 0 1 0"
			/>
		</filter>
		<filter id="area-tritanopia" color-interpolation-filters="sRGB">
			<feColorMatrix
				type="matrix"
				values="1.255528 -0.076749 -0.178779 0 0
					-0.078411 0.930809 0.147602 0 0
					0.004733 0.691367 0.303900 0 0
					0 0 0 1 0"
			/>
		</filter>
	</defs>
</svg>

{#key locale}
	{@render children()}
{/key}

<div style="display:none">
	{#each locales as locale (locale)}
		<a href={localizeHref(page.url.pathname, { locale })}>{locale}</a>
	{/each}
</div>

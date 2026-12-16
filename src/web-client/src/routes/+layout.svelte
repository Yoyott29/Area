<script>
	import { onMount } from 'svelte';
	import { page } from '$app/state';
	import { locales, localizeHref } from '#lib/paraglide/runtime.js';
	import { locale } from '#lib/state/locale.svelte.js';
	import { theme } from '#lib/state/theme.svelte.js';
	import { Toaster } from '#lib/ui';
	import favicon from '#lib/assets/favicon.svg';
	import '@fontsource-variable/geist';
	import '@fontsource-variable/geist-mono';
	import '#lib/styles/tokens.css';
	import '#lib/styles/base.css';

	let { children } = $props();

	const colorVisionKey = 'area-color-vision-simulation';

	onMount(() => {
		theme.init();
		// Re-apply the color vision simulation chosen in the settings.
		try {
			const saved = localStorage.getItem(colorVisionKey);
			if (saved && saved !== 'none') document.documentElement.dataset.colorVision = saved;
		} catch {
			// No storage: no simulation.
		}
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

{#key locale.current}
	{@render children()}
{/key}

<Toaster />

<!-- Lets crawlers (and the "url" strategy, if enabled) discover every locale. -->
<div hidden>
	{#each locales as code (code)}
		<a href={localizeHref(page.url.pathname, { locale: code })}>{code}</a>
	{/each}
</div>

<style>
	.color-vision-filter-definitions {
		position: absolute;
		width: 0;
		height: 0;
		overflow: hidden;
	}
</style>

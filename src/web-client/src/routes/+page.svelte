<script>
	import { onMount } from 'svelte';
	import { PUBLIC_API_URL } from '$app/env/public';
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import FeatureCard from '#lib/components/FeatureCard.svelte';

	let apiStatus = $state('loading');
	let apiError = $state('');
	let services = $state([]);

	onMount(() => {
		const controller = new AbortController();
		if (!PUBLIC_API_URL) {
			apiError = 'PUBLIC_API_URL is not configured';
			apiStatus = 'failed';
			return () => controller.abort();
		}

		const apiUrl = `${PUBLIC_API_URL.replace(/\/+$/, '')}/about.json`;

		fetch(apiUrl, { signal: controller.signal })
			.then((response) => {
				if (!response.ok) {
					throw new Error(`GET /about.json returned HTTP ${response.status}`);
				}
				return response.json();
			})
			.then((catalog) => {
				if (
					!Array.isArray(catalog?.server?.services) ||
					catalog.server.services.some(
						(service) =>
							typeof service.name !== 'string' ||
							typeof service.display_name !== 'string' ||
							!Array.isArray(service.actions) ||
							!Array.isArray(service.reactions)
					)
				) {
					throw new Error('The API returned an invalid service catalogue');
				}
				services = catalog.server.services;
				apiStatus = 'connected';
			})
			.catch((error) => {
				if (error instanceof Error && error.name === 'AbortError') return;
				console.error('Unable to load the AREA API catalogue', error);
				apiError = error instanceof Error ? error.message : String(error);
				apiStatus = 'failed';
			});

		return () => controller.abort();
	});
</script>

<svelte:head>
	<title>{m.page_title()}</title>
	<meta name="description" content={m.welcome_description()} />
</svelte:head>

<AppHeader />

<main>
	<section class="hero" aria-labelledby="welcome-title">
		<p class="eyebrow">{m.hero_eyebrow()}</p>
		<h1 id="welcome-title">{m.welcome_title()}</h1>
		<p class="intro">{m.welcome_description()}</p>
	</section>

	<section class="api-catalog" aria-labelledby="api-title">
		<h2 id="api-title">{m.api_title()}</h2>
		{#if apiStatus === 'loading'}
			<p role="status" aria-live="polite">{m.api_loading()}</p>
		{:else if apiStatus === 'connected'}
			<p class="api-status connected" role="status" aria-live="polite">{m.api_connected()}</p>
			<div class="service-grid">
				{#each services as service (service.name)}
					<article class="service-card">
						<h3>{service.display_name}</h3>
						<p>
							{m.api_service_counts({
								actions: service.actions.length,
								reactions: service.reactions.length
							})}
						</p>
					</article>
				{/each}
			</div>
		{:else}
			<p class="api-status failed" role="alert">{m.api_failed()}</p>
			<details class="api-error">
				<summary>{m.api_error_details()}</summary>
				<code>{apiError}</code>
			</details>
		{/if}
	</section>

	<section class="features" aria-labelledby="features-title">
		<h2 id="features-title">{m.features_title()}</h2>
		<div class="feature-grid">
			<FeatureCard title={m.trigger_title()} description={m.trigger_description()} />
			<FeatureCard title={m.condition_title()} description={m.condition_description()} />
			<FeatureCard title={m.action_title()} description={m.action_description()} />
		</div>
	</section>
</main>

<style>
	main {
		width: min(100% - 2rem, 72rem);
		margin-inline: auto;
		padding-block: clamp(3rem, 10vw, 7rem);
	}

	.hero {
		max-width: 48rem;
		margin-bottom: clamp(3rem, 8vw, 6rem);
	}

	.eyebrow {
		color: #ff8a3d;
		font-family: var(--font-display);
		font-size: 0.8rem;
		letter-spacing: 0.16em;
		text-transform: uppercase;
	}

	h1,
	h2 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		line-height: 1.15;
	}

	h1 {
		max-width: 14ch;
		font-size: clamp(2.5rem, 8vw, 5rem);
	}

	h2 {
		font-size: clamp(1.5rem, 4vw, 2rem);
	}

	.intro {
		max-width: 55ch;
		margin: 1.25rem 0 0;
		color: #aab9b1;
		font-size: clamp(1.05rem, 2.5vw, 1.25rem);
		line-height: 1.7;
	}

	.api-catalog {
		display: grid;
		gap: 1rem;
		margin-bottom: clamp(3rem, 8vw, 6rem);
	}

	.api-status {
		margin: 0;
	}

	.connected {
		color: #9de0b5;
	}

	.failed {
		color: #ff9a8b;
	}

	.service-grid {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(min(100%, 14rem), 1fr));
		gap: 1rem;
	}

	.service-card {
		padding: 1rem;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	.service-card h3 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
	}

	.service-card p {
		margin: 0.5rem 0 0;
		color: #aab9b1;
	}

	.api-error {
		color: #aab9b1;
		overflow-wrap: anywhere;
	}

	.api-error code {
		display: block;
		margin-top: 0.5rem;
	}

	.features {
		display: grid;
		gap: 1.25rem;
	}

	.feature-grid {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(min(100%, 14rem), 1fr));
		gap: 1rem;
	}
</style>

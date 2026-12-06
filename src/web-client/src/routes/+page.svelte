<script>
	import { m } from '#lib/paraglide/messages.js';
	import AppHeader from '#lib/components/AppHeader.svelte';
	import FeatureCard from '#lib/components/FeatureCard.svelte';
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

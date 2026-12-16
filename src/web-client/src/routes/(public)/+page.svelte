<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { apiBaseUrl } from '#lib/api/client.js';
	import { href } from '#lib/nav.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { locale } from '#lib/state/locale.svelte.js';
	import { session } from '#lib/state/session.svelte.js';
	import { Button, Icon, Logo, Segmented, ServiceIcon, ThemeToggle } from '#lib/ui';
	import WorkflowHero from '#lib/landing/WorkflowHero.svelte';

	// Shown until about.json answers (or when the API is down).
	const FALLBACK = [
		['github', 'GitHub', '#181717'],
		['discord', 'Discord', '#5865F2'],
		['gmail', 'Gmail', '#EA4335'],
		['slack', 'Slack', '#4A154B'],
		['notion', 'Notion', '#000000'],
		['spotify', 'Spotify', '#1DB954'],
		['telegram', 'Telegram', '#26A5E4'],
		['trello', 'Trello', '#0052CC'],
		['twitch', 'Twitch', '#9146FF'],
		['reddit', 'Reddit', '#FF4500'],
		['dropbox', 'Dropbox', '#0061FF'],
		['stripe', 'Stripe', '#635BFF']
	].map(([icon, display_name, color]) => ({ name: icon, icon, display_name, color }));

	onMount(() => {
		catalog.load();
	});

	const all = $derived(catalog.services.filter((service) => service.name !== 'core'));
	const real = $derived(all.filter((service) => service.icon));
	const marquee = $derived(real.length >= 6 ? real : FALLBACK);
	const loaded = $derived(real.length >= 6);
	const SHOWN = 30;
	const shown = $derived(marquee.slice(0, SHOWN));
	const rest = $derived(Math.max(0, marquee.length - SHOWN));

	const languages = $derived(
		locale.all.map((code) => ({
			value: code,
			label: code.toUpperCase(),
			ariaLabel: code === 'fr' ? m.common_language_fr() : m.common_language_en()
		}))
	);

	const features = $derived([
		{ icon: 'canvas', title: m.landing_feature_canvas_title(), text: m.landing_feature_canvas_text(), wide: true },
		{ icon: 'split', title: m.landing_feature_logic_title(), text: m.landing_feature_logic_text() },
		{ icon: 'code', title: m.landing_feature_code_title(), text: m.landing_feature_code_text() },
		{ icon: 'retry', title: m.landing_feature_retry_title(), text: m.landing_feature_retry_text() },
		{ icon: 'logs', title: m.landing_feature_logs_title(), text: m.landing_feature_logs_text() },
		{ icon: 'webhook', title: m.landing_feature_catalog_title(), text: m.landing_feature_catalog_text(), wide: true },
		{ icon: 'globe', title: m.landing_feature_access_title(), text: m.landing_feature_access_text() }
	]);

	const steps = $derived([
		{ icon: 'plug', title: m.landing_how_step1_title(), text: m.landing_how_step1_text() },
		{ icon: 'workflow', title: m.landing_how_step2_title(), text: m.landing_how_step2_text() },
		{ icon: 'zap', title: m.landing_how_step3_title(), text: m.landing_how_step3_text() }
	]);

	const api = apiBaseUrl();
</script>

<svelte:head>
	<title>AREA</title>
	<meta name="description" content={m.landing_tagline()} />
</svelte:head>

{#snippet ctas(size)}
	{#if session.isAuthenticated}
		<Button variant="primary" {size} iconRight="arrow-right" href={href('/dashboard')}>{m.nav_open_app()}</Button>
	{:else}
		<Button variant="primary" {size} iconRight="arrow-right" href={href('/register')}>{m.nav_get_started()}</Button>
		<Button {size} href={href('/login')}>{m.nav_sign_in()}</Button>
	{/if}
{/snippet}

<div class="landing">
	<header class="top">
		<div class="bar">
			<a href={href('/')} aria-label={m.nav_home()}><Logo size={26} /></a>
			<nav aria-label={m.landing_nav_label()}>
				<a href="#features">{m.landing_nav_features()}</a>
				<a href="#how">{m.landing_nav_how()}</a>
				<a href="#services">{m.landing_nav_services()}</a>
			</nav>
			<span class="spacer"></span>
			<Segmented label={m.common_language_label()} size="sm" options={languages} value={locale.current} onchange={(code) => locale.set(code)} />
			<ThemeToggle size="sm" tooltipPlacement="bottom" />
			<span class="top-cta">
				{#if session.isAuthenticated}
					<Button variant="primary" size="sm" href={href('/dashboard')}>{m.nav_open_app()}</Button>
				{:else}
					<Button variant="ghost" size="sm" href={href('/login')}>{m.nav_sign_in()}</Button>
					<Button variant="primary" size="sm" href={href('/register')}>{m.nav_get_started()}</Button>
				{/if}
			</span>
		</div>
	</header>

	<main id="main">
		<section class="hero">
			<div class="shell hero-grid">
				<div class="hero-copy">
					<h1><span>{m.landing_hero_a()}</span> <span>{m.landing_hero_b()}</span></h1>
					<p class="lead">{m.landing_hero_sub()}</p>
					<div class="row wrap">{@render ctas('lg')}</div>
				</div>
				<WorkflowHero />
			</div>
		</section>

		<section id="services" class="shell block" aria-labelledby="services-title">
			<div class="head">
				<h2 id="services-title">{loaded ? m.landing_services_title({ count: all.length }) : m.landing_nav_services()}</h2>
				<p>{m.landing_services_hint()}</p>
			</div>
			<ul class="chips" aria-label={m.landing_services_label()}>
				{#each shown as service (service.name)}
					<li><ServiceIcon {service} size="sm" /><span>{service.display_name}</span></li>
				{/each}
				{#if loaded && rest > 0}<li class="more mono">+{rest}</li>{/if}
			</ul>
		</section>

		<section id="features" class="shell block" aria-labelledby="features-title">
			<div class="head">
				<h2 id="features-title">{m.landing_features_title()}</h2>
				<p>{m.landing_features_hint()}</p>
			</div>
			<ul class="features">
				{#each features as feature (feature.icon)}
					<li class:wide={feature.wide}>
						<span class="ficon"><Icon name={feature.icon} size={16} /></span>
						<h3>{feature.title}</h3>
						<p>{feature.text}</p>
					</li>
				{/each}
			</ul>
		</section>

		<section id="how" class="shell block" aria-labelledby="how-title">
			<div class="head">
				<h2 id="how-title">{m.landing_how_title()}</h2>
			</div>
			<ol class="steps">
				{#each steps as step, i (step.icon)}
					<li>
						<span class="num mono" aria-hidden="true">{i + 1}</span>
						<h3>{step.title}</h3>
						<p>{step.text}</p>
					</li>
				{/each}
			</ol>
		</section>

		<section class="shell block">
			<div class="final">
				<h2>{m.landing_final_title()}</h2>
				<p>{m.landing_final_text()}</p>
				<div class="row wrap">{@render ctas('lg')}</div>
			</div>
		</section>
	</main>

	<footer>
		<div class="shell foot">
			<Logo size={20} />
			<span class="muted">{m.landing_footer_project()}</span>
			<span class="spacer"></span>
			<nav class="row wrap" aria-label={m.landing_footer_nav()}>
				{#if api}
					<a href="{api}/swagger" target="_blank" rel="noreferrer">{m.landing_footer_api()}</a>
					<a href="{api}/about.json" target="_blank" rel="noreferrer" class="mono">{m.landing_footer_about()}</a>
				{/if}
			</nav>
		</div>
	</footer>
</div>

<style>
	.landing {
		background: var(--bg);
		color: var(--text-1);
	}
	.shell {
		width: 100%;
		max-width: 1180px;
		margin-inline: auto;
		padding-inline: var(--page-pad-x);
	}
	.top {
		position: sticky;
		top: 0;
		z-index: var(--z-sticky, 20);
		border-bottom: 1px solid var(--line);
		background: var(--bg);
	}
	.bar {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		max-width: 1180px;
		margin-inline: auto;
		padding: var(--space-3) var(--page-pad-x);
	}
	.bar nav {
		display: flex;
		gap: var(--space-1);
		margin-left: var(--space-6);
	}
	.bar nav a {
		padding: var(--space-1) var(--space-3);
		border-radius: var(--radius);
		color: var(--text-2);
		font-size: var(--text-sm);
		text-decoration: none;
		transition:
			color var(--dur-1) var(--ease-out),
			background-color var(--dur-1) var(--ease-out);
	}
	.bar nav a:hover {
		color: var(--text-1);
		background: var(--surface-2);
	}
	.top-cta {
		display: inline-flex;
		gap: var(--space-1);
		margin-left: var(--space-2);
	}
	@media (max-width: 860px) {
		.bar nav {
			display: none;
		}
	}
	@media (max-width: 520px) {
		.top-cta :global(a:first-child:not(:last-child)) {
			display: none;
		}
	}

	.hero {
		display: flex;
		align-items: center;
		min-height: min(760px, calc(100dvh - 56px));
		padding-block: var(--space-12);
		border-bottom: 1px solid var(--line-faint);
	}
	.hero-grid {
		display: grid;
		grid-template-columns: minmax(0, 6fr) minmax(0, 6fr);
		align-items: center;
		gap: var(--space-12);
	}
	@media (max-width: 960px) {
		.hero {
			min-height: 0;
			padding-block: var(--space-10);
		}
		.hero-grid {
			grid-template-columns: minmax(0, 1fr);
			gap: var(--space-10);
		}
	}
	.hero-copy {
		display: flex;
		flex-direction: column;
		align-items: flex-start;
		gap: var(--space-6);
	}
	h1 {
		margin: 0;
		font-size: var(--text-display);
		line-height: 1.04;
		letter-spacing: var(--tracking-tight);
		font-weight: var(--weight-medium);
		text-wrap: balance;
	}
	h1 span {
		display: block;
	}
	.lead {
		margin: 0;
		max-width: 46ch;
		color: var(--text-2);
		font-size: var(--text-lg);
		line-height: var(--leading-relaxed);
	}

	.head {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		margin-bottom: var(--space-8);
	}
	.head h2 {
		margin: 0;
		font-size: var(--text-3xl);
		font-weight: var(--weight-medium);
		letter-spacing: var(--tracking-tight);
		line-height: var(--leading-tight);
	}
	.head p {
		margin: 0;
		max-width: 56ch;
		color: var(--text-2);
	}
	.chips {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-2);
		margin: 0;
		padding: 0;
		list-style: none;
	}
	.chips li {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		height: var(--control-lg);
		padding: 0 var(--space-3) 0 var(--space-2);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-1);
		color: var(--text-2);
		font-size: var(--text-sm);
		white-space: nowrap;
	}
	.chips li.more {
		padding: 0 var(--space-3);
		border-style: dashed;
		color: var(--text-3);
	}

	.block {
		padding-block: var(--space-16) 0;
	}
	.features {
		display: grid;
		grid-template-columns: repeat(3, minmax(0, 1fr));
		gap: 1px;
		margin: 0;
		padding: 0;
		list-style: none;
		border: 1px solid var(--line);
		border-radius: var(--radius-xl);
		background: var(--line);
		overflow: hidden;
	}
	.features li {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		padding: var(--space-6);
		background: var(--surface-1);
	}
	.features li.wide {
		grid-column: span 2;
	}
	.ficon {
		display: inline-grid;
		place-items: center;
		width: 32px;
		height: 32px;
		margin-bottom: var(--space-2);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-3);
		color: var(--text-2);
	}
	h3 {
		margin: 0;
		font-size: var(--text-md, 1rem);
		font-weight: var(--weight-medium);
	}
	li p {
		margin: 0;
		max-width: 52ch;
		color: var(--text-2);
		font-size: var(--text-sm);
		line-height: var(--leading-relaxed);
	}
	@media (max-width: 900px) {
		.features {
			grid-template-columns: minmax(0, 1fr);
		}
		.features li.wide {
			grid-column: auto;
		}
	}

	.steps {
		display: grid;
		grid-template-columns: repeat(3, minmax(0, 1fr));
		gap: var(--space-8);
		margin: 0;
		padding: 0;
		list-style: none;
		counter-reset: step;
	}
	.steps li {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		padding-top: var(--space-5, 1.25rem);
		border-top: 1px solid var(--line-strong);
	}
	.num {
		color: var(--text-3);
		font-size: var(--text-sm);
	}
	@media (max-width: 800px) {
		.steps {
			grid-template-columns: minmax(0, 1fr);
			gap: var(--space-6);
		}
	}

	.final {
		display: flex;
		flex-direction: column;
		align-items: flex-start;
		gap: var(--space-4);
		padding: clamp(var(--space-8), 6vw, var(--space-16));
		border: 1px solid var(--line-strong);
		border-radius: var(--radius-xl);
		background-color: var(--surface-1);
	}
	.final h2 {
		margin: 0;
		max-width: 20ch;
		font-size: var(--text-4xl);
		font-weight: var(--weight-medium);
		letter-spacing: var(--tracking-tight);
		line-height: var(--leading-tight);
	}
	.final p {
		margin: 0;
		color: var(--text-2);
	}

	footer {
		margin-top: var(--space-16);
		border-top: 1px solid var(--line-faint);
	}
	.foot {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: var(--space-4);
		padding-block: var(--space-6);
		font-size: var(--text-sm);
	}
	.foot a {
		color: var(--text-2);
		text-decoration: none;
	}
	.foot a:hover {
		color: var(--text-1);
		text-decoration: underline;
	}
</style>

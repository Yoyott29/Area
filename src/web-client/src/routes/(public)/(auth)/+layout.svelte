<script>
	import { m } from '#lib/paraglide/messages.js';
	import { href } from '#lib/nav.js';
	import { locale } from '#lib/state/locale.svelte.js';
	import { Icon, Logo, Segmented, Signal, ThemeToggle } from '#lib/ui';

	let { children } = $props();

	const languages = $derived(
		locale.all.map((code) => ({
			value: code,
			label: code.toUpperCase(),
			ariaLabel: code === 'fr' ? m.common_language_fr() : m.common_language_en()
		}))
	);
</script>

<div class="auth-shell">
	<aside class="brand" aria-hidden="false">
		<a href={href('/')} class="logo-link" aria-label={m.nav_home()}><Logo size={28} /></a>

		<div class="pitch">
			<h2 class="display">{m.auth_brand_title()}</h2>
			<p>{m.auth_brand_text()}</p>
		</div>

		<div class="diagram" role="img" aria-label={m.auth_brand_diagram_label()}>
			<div class="node trigger"><Icon name="zap" size={14} />{m.auth_brand_node_trigger()}</div>
			<div class="wire"><Signal /></div>
			<div class="node logic"><Icon name="split" size={14} />{m.auth_brand_node_condition()}</div>
			<div class="branches">
				<div class="branch">
					<span class="tag then">{m.common_branch_then()}</span>
					<div class="wire"><Signal tone="then" /></div>
					<div class="node">{m.auth_brand_node_then()}</div>
				</div>
				<div class="branch">
					<span class="tag else">{m.common_branch_else()}</span>
					<div class="wire"><Signal tone="else" /></div>
					<div class="node">{m.auth_brand_node_else()}</div>
				</div>
			</div>
		</div>
	</aside>

	<div class="panel">
		<div class="tools">
			<a class="back" href={href('/')}><Icon name="arrow-left" size={14} />{m.auth_back_home()}</a>
			<span class="spacer"></span>
			<Segmented
				label={m.common_language_label()}
				size="sm"
				options={languages}
				value={locale.current}
				onchange={(code) => locale.set(code)}
			/>
			<ThemeToggle size="sm" tooltipPlacement="bottom" />
		</div>
		<main id="main" class="center">{@render children()}</main>
	</div>
</div>

<style>
	.auth-shell {
		display: grid;
		grid-template-columns: minmax(0, 5fr) minmax(0, 6fr);
		min-height: 100dvh;
		background: var(--bg);
	}
	.brand {
		display: flex;
		flex-direction: column;
		justify-content: space-between;
		gap: var(--space-10);
		padding: var(--space-10);
		border-right: 1px solid var(--line);
		background-color: var(--surface-1);
	}
	.logo-link {
		align-self: flex-start;
	}
	.pitch h2 {
		margin: 0;
		max-width: 20ch;
		font-size: clamp(1.75rem, 2.8vw, 2.5rem);
		line-height: var(--leading-tight);
		color: var(--text-1);
	}
	.pitch p {
		max-width: 44ch;
		margin: var(--space-4) 0 0;
		color: var(--text-2);
		line-height: var(--leading-relaxed);
	}
	.diagram {
		display: grid;
		gap: var(--space-2);
		justify-items: start;
		max-width: 340px;
	}
	.node {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
		padding: var(--space-2) var(--space-3);
		border: 1px solid var(--line-strong);
		border-radius: var(--radius);
		background: var(--surface-2);
		color: var(--text-1);
		font-size: var(--text-sm);
	}
	.node.trigger :global(svg) {
		color: var(--accent-text);
	}
	.node.logic :global(svg) {
		color: var(--text-2);
	}
	.wire {
		width: 56px;
		margin-left: var(--space-4);
		transform: rotate(90deg);
		transform-origin: left center;
		height: 28px;
		display: flex;
		align-items: center;
	}
	.branches {
		display: grid;
		gap: var(--space-2);
	}
	.branch {
		display: flex;
		align-items: center;
		gap: var(--space-3);
	}
	.branch .wire {
		transform: none;
		height: auto;
		width: 40px;
		margin: 0;
	}
	.tag {
		font-family: var(--font-mono);
		font-size: var(--text-xs);
		width: 3.5ch;
	}
	.tag.then {
		color: var(--branch-then);
	}
	.tag.else {
		color: var(--branch-else);
	}

	.panel {
		display: flex;
		flex-direction: column;
		padding: var(--space-4) var(--space-6) var(--space-8);
		min-width: 0;
	}
	.tools {
		display: flex;
		align-items: center;
		gap: var(--space-2);
	}
	.back {
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
		color: var(--text-2);
		font-size: var(--text-sm);
	}
	.back:hover {
		color: var(--text-1);
	}
	.center {
		flex: 1;
		display: grid;
		place-items: center;
		padding-block: var(--space-8);
	}
	.center:focus {
		outline: none;
	}

	@media (max-width: 899px) {
		.auth-shell {
			grid-template-columns: minmax(0, 1fr);
		}
		.brand {
			display: none;
		}
	}
</style>

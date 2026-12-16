<script>
	import { goto } from '$app/navigation';
	import { page } from '$app/state';
	import { MediaQuery } from 'svelte/reactivity';
	import { m } from '#lib/paraglide/messages.js';
	import { href, loginHref } from '#lib/nav.js';
	import { locale } from '#lib/state/locale.svelte.js';
	import { pageMeta } from '#lib/state/page-meta.svelte.js';
	import { session } from '#lib/state/session.svelte.js';
	import { Avatar, Button, Drawer, Icon, IconButton, Logo, Menu, ThemeToggle } from '#lib/ui';

	let { children } = $props();

	const COLLAPSE_KEY = 'area:sidebar-collapsed';
	const compactQuery = new MediaQuery('max-width: 899px');
	const compact = $derived(compactQuery.current);

	let collapsed = $state(readCollapsed());
	let drawerOpen = $state(false);

	function readCollapsed() {
		try {
			return localStorage.getItem(COLLAPSE_KEY) === '1';
		} catch {
			return false;
		}
	}

	function toggleCollapsed() {
		collapsed = !collapsed;
		try {
			localStorage.setItem(COLLAPSE_KEY, collapsed ? '1' : '0');
		} catch {
			// The choice lasts for this page only.
		}
	}

	const items = $derived([
		{ path: '/dashboard', icon: 'dashboard', label: m.nav_dashboard() },
		{ path: '/workflows', icon: 'workflow', label: m.nav_workflows() },
		{ path: '/editor/new', icon: 'canvas', label: m.nav_editor(), match: '/editor' },
		{ path: '/services', icon: 'plug', label: m.nav_services() },
		{ path: '/logs', icon: 'logs', label: m.nav_logs() },
		{ path: '/settings', icon: 'settings', label: m.nav_settings() }
	]);

	const pathname = $derived(page.url.pathname);
	function isActive(item) {
		const base = item.match ?? item.path;
		return pathname === base || pathname.startsWith(`${base}/`);
	}

	const email = $derived(session.user?.email ?? '');
	const rail = $derived(collapsed && !compact);

	// Close the mobile drawer when navigating.
	$effect(() => {
		pathname;
		drawerOpen = false;
	});

	// A 401 anywhere clears the token: go back to the sign-in page.
	$effect(() => {
		if (!session.isAuthenticated) goto(loginHref(page.url.pathname + page.url.search));
	});

	function signOut() {
		session.logout();
		goto(loginHref());
	}

	const accountItems = $derived([
		...locale.all.map((code) => ({
			id: `lang-${code}`,
			label: code === 'fr' ? m.common_language_fr() : m.common_language_en(),
			icon: 'globe',
			checked: locale.current === code,
			onselect: () => locale.set(code)
		})),
		{ separator: true },
		{ id: 'out', label: m.nav_sign_out(), icon: 'log-out', danger: true, onselect: signOut }
	]);
</script>

{#snippet navList(isRail)}
	<nav aria-label={m.nav_primary_label()}>
		<ul>
			{#each items as item (item.path)}
				{@const active = isActive(item)}
				<li>
					<a
						class={['nav-link', { active }]}
						href={href(item.path)}
						aria-current={active ? 'page' : undefined}
						aria-label={isRail ? item.label : undefined}
						title={isRail ? item.label : undefined}
					>
						<Icon name={item.icon} size={16} />
						{#if !isRail}<span>{item.label}</span>{/if}
					</a>
				</li>
			{/each}
		</ul>
	</nav>
{/snippet}

{#snippet sidebarBody(isRail)}
	<div class="brand">
		<a href={href('/dashboard')} aria-label={m.nav_home()} class="brand-link">
			<Logo size={24} wordmark={!isRail} />
		</a>
	</div>
	<div class="cta">
		{#if isRail}
			<IconButton
				icon="plus"
				label={m.nav_new_workflow()}
				variant="primary"
				href={href('/workflows/new')}
				tooltipPlacement="right"
			/>
		{:else}
			<Button variant="primary" icon="plus" full href={href('/workflows/new')}>{m.nav_new_workflow()}</Button>
		{/if}
	</div>
	{@render navList(isRail)}
	<div class={['account', { rail: isRail }]}>
		<Menu items={accountItems} label={m.nav_user_menu()} placement="top" align="start">
			{#snippet trigger(props)}
				<button type="button" class="user" title={email || undefined} {...props}>
					<Avatar name={email} size={26} />
					{#if !isRail}
						<span class="email truncate">{email}</span>
						<Icon name="chevrons-up-down" size={14} />
					{/if}
				</button>
			{/snippet}
			{#snippet header()}
				<span class="signed">{m.nav_signed_in_as({ email })}</span>
			{/snippet}
		</Menu>
		<ThemeToggle size="sm" tooltipPlacement={isRail ? 'right' : 'top'} />
	</div>
{/snippet}

<a class="skip-link" href="#main">{m.common_skip_to_content()}</a>

<div class={['shell', { rail }]}>
	{#if !compact}
		<aside class="sidebar" aria-label={m.nav_primary_label()}>
			{@render sidebarBody(rail)}
			<div class="collapse">
				<IconButton
					icon="panel-left"
					size="sm"
					label={collapsed ? m.nav_expand() : m.nav_collapse()}
					pressed={collapsed}
					tooltipPlacement="right"
					onclick={toggleCollapsed}
				/>
			</div>
		</aside>
	{:else}
		<Drawer bind:open={drawerOpen} side="left" width="280px" title={m.nav_primary_label()} hideHeader>
			<div class="drawer-body">{@render sidebarBody(false)}</div>
		</Drawer>
	{/if}

	<div class="content">
		<header class="topbar">
			{#if compact}
				<IconButton icon="menu" label={m.nav_open_menu()} onclick={() => (drawerOpen = true)} />
			{/if}
			<div class="titles">
				{#if pageMeta.breadcrumbs.length}
					<nav class="crumbs" aria-label={m.nav_breadcrumb()}>
						<ol>
							{#each pageMeta.breadcrumbs as crumb, index (index)}
								<li>
									{#if crumb.href}<a href={crumb.href}>{crumb.label}</a>{:else}{crumb.label}{/if}
									<Icon name="chevron-right" size={12} />
								</li>
							{/each}
						</ol>
					</nav>
				{/if}
				<h1 class="truncate">{pageMeta.title}</h1>
			</div>
			<div class="actions">{@render pageMeta.actions?.()}</div>
		</header>
		<main id="main" tabindex="-1" class={{ bleed: pageMeta.fullBleed }}>
			{@render children()}
		</main>
	</div>
</div>

<style>
	.skip-link {
		position: fixed;
		top: var(--space-2);
		left: var(--space-2);
		z-index: calc(var(--z-tooltip) + 1);
		padding: var(--space-2) var(--space-3);
		border-radius: var(--radius);
		background: var(--primary);
		color: var(--on-primary);
		font-weight: var(--weight-medium);
		transform: translateY(-200%);
	}
	.skip-link:focus {
		transform: none;
	}

	.shell {
		display: grid;
		grid-template-columns: var(--sidebar-width) minmax(0, 1fr);
		height: 100dvh;
		background: var(--bg);
	}
	.shell.rail {
		grid-template-columns: var(--sidebar-collapsed) minmax(0, 1fr);
	}
	@media (max-width: 899px) {
		.shell {
			grid-template-columns: minmax(0, 1fr);
		}
	}

	.sidebar,
	.drawer-body {
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
		padding: var(--space-3);
		min-height: 0;
	}
	.sidebar {
		position: relative;
		z-index: var(--z-sidebar);
		border-right: 1px solid var(--line);
		background: var(--surface-1);
		overflow-y: auto;
	}
	.drawer-body {
		height: 100%;
	}

	.brand {
		display: flex;
		align-items: center;
		min-height: var(--control-lg);
		padding-inline: var(--space-1);
	}
	.brand-link {
		border-radius: var(--radius-sm);
	}
	.cta {
		display: flex;
	}
	.rail .cta {
		justify-content: center;
	}

	nav ul {
		display: flex;
		flex-direction: column;
		gap: 2px;
		margin: 0;
		padding: 0;
		list-style: none;
	}
	.nav-link {
		display: flex;
		text-decoration: none;
		align-items: center;
		gap: var(--space-2);
		min-height: var(--control-md);
		padding: 0 var(--space-2);
		border-radius: var(--radius);
		color: var(--text-2);
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		transition:
			background-color var(--dur-1) var(--ease-out),
			color var(--dur-1) var(--ease-out);
	}
	.rail .nav-link {
		justify-content: center;
		padding: 0;
	}
	.nav-link:hover {
		background: var(--surface-3);
		color: var(--text-1);
	}
	/* active = one surface step + a hairline, text goes to primary; the accent is not used here */
	.nav-link.active {
		background: var(--surface-3);
		color: var(--text-1);
		box-shadow: inset 0 0 0 1px var(--line-strong);
	}
	.nav-link.active :global(svg) {
		color: var(--text-1);
	}

	.account {
		display: flex;
		align-items: center;
		gap: var(--space-1);
		margin-top: auto;
		padding-top: var(--space-3);
		border-top: 1px solid var(--line);
	}
	.account :global(.menu-root) {
		flex: 1;
		min-width: 0;
	}
	.account.rail {
		flex-direction: column-reverse;
	}
	.user {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		width: 100%;
		min-height: var(--control-lg);
		padding: 0 var(--space-2);
		border: 0;
		border-radius: var(--radius);
		background: none;
		color: var(--text-1);
		font: inherit;
		font-size: var(--text-sm);
		text-align: left;
		cursor: pointer;
	}
	.rail .user {
		justify-content: center;
		padding: 0;
	}
	.user:hover {
		background: var(--surface-3);
	}
	.email {
		flex: 1;
	}
	.signed {
		display: block;
		padding: var(--space-2) var(--space-3);
		color: var(--text-3);
		font-size: var(--text-xs);
		overflow-wrap: anywhere;
	}
	.collapse {
		display: flex;
		justify-content: flex-end;
	}
	.rail .collapse {
		justify-content: center;
	}

	.content {
		display: flex;
		flex-direction: column;
		min-width: 0;
		min-height: 0;
	}
	.topbar {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		flex: none;
		height: var(--topbar-height);
		padding-inline: var(--page-pad-x);
		border-bottom: 1px solid var(--line);
		background: var(--bg);
	}
	.titles {
		display: flex;
		flex-direction: column;
		justify-content: center;
		min-width: 0;
		flex: 1;
	}
	h1 {
		margin: 0;
		font-size: var(--text-xl);
		font-weight: var(--weight-medium);
		line-height: var(--leading-tight);
	}
	.crumbs ol {
		display: flex;
		gap: var(--space-1);
		margin: 0;
		padding: 0;
		list-style: none;
		color: var(--text-3);
		font-size: var(--text-xs);
	}
	.crumbs li {
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
	}
	.crumbs li:last-child :global(svg) {
		display: none;
	}
	.crumbs a:hover {
		color: var(--text-1);
	}
	.actions {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		flex: none;
	}

	main {
		flex: 1;
		min-height: 0;
		overflow-y: auto;
	}
	main:focus {
		outline: none;
	}
	main.bleed {
		overflow: hidden;
	}
</style>

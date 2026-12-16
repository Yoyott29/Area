<script>
	import { goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { apiBaseUrl } from '#lib/api/client.js';
	import { href } from '#lib/nav.js';
	import { locale } from '#lib/state/locale.svelte.js';
	import { session } from '#lib/state/session.svelte.js';
	import { theme } from '#lib/state/theme.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { Button, PageMeta, Segmented, Select } from '#lib/ui';
	import pkg from '../../../../package.json';

	const STORAGE_KEY = 'area-color-vision-simulation';
	const MODES = ['none', 'protanopia', 'deuteranopia', 'tritanopia'];

	let vision = $state(readVision());
	let storageError = $state(false);

	function readVision() {
		try {
			const saved = localStorage.getItem(STORAGE_KEY);
			return MODES.includes(saved) ? saved : 'none';
		} catch {
			return 'none';
		}
	}

	function setVision(mode) {
		if (!MODES.includes(mode)) return;
		vision = mode;
		if (mode === 'none') delete document.documentElement.dataset.colorVision;
		else document.documentElement.dataset.colorVision = mode;
		try {
			localStorage.setItem(STORAGE_KEY, mode);
			storageError = false;
		} catch {
			storageError = true;
		}
	}

	const themes = $derived([
		{ value: 'dark', label: m.settings_theme_dark(), icon: 'moon' },
		{ value: 'light', label: m.settings_theme_light(), icon: 'sun' },
		{ value: 'system', label: m.settings_theme_system(), icon: 'sliders' }
	]);
	const languages = $derived(
		locale.all.map((code) => ({
			value: code,
			label: code === 'fr' ? 'Français' : 'English',
			ariaLabel: code === 'fr' ? m.common_language_fr() : m.common_language_en()
		}))
	);
	const visionOptions = $derived([
		{ value: 'none', label: m.settings_color_vision_none() },
		{ value: 'protanopia', label: m.settings_color_vision_protanopia() },
		{ value: 'deuteranopia', label: m.settings_color_vision_deuteranopia() },
		{ value: 'tritanopia', label: m.settings_color_vision_tritanopia() }
	]);

	const api = apiBaseUrl();

	function signOut() {
		session.logout();
		toast.info(m.nav_signed_out());
		goto(href('/login'));
	}
</script>

<PageMeta title={m.settings_title()} />

<div class="page narrow">
	<section aria-labelledby="s-account">
		<h2 id="s-account">{m.settings_account_title()}</h2>
		<div class="rows">
			<div class="row">
				<span class="lbl">{m.settings_account_email()}</span>
				<span class="val mono">{session.user?.email ?? '–'}</span>
			</div>
			<div class="row">
				<span class="lbl">{m.settings_account_hint()}</span>
				<Button variant="danger-ghost" size="sm" icon="log-out" onclick={signOut}>{m.settings_account_sign_out()}</Button>
			</div>
		</div>
	</section>

	<section aria-labelledby="s-appearance">
		<h2 id="s-appearance">{m.settings_appearance_title()}</h2>
		<div class="rows">
			<div class="row">
				<span class="lbl">{m.settings_theme_label()}</span>
				<Segmented label={m.settings_theme_label()} options={themes} value={theme.preference} onchange={(v) => theme.set(v)} />
			</div>
			<div class="row">
				<span class="lbl">{m.settings_language_label()}</span>
				<Segmented label={m.common_language_label()} options={languages} value={locale.current} onchange={(code) => locale.set(code)} />
			</div>
			<div class="row">
				<div class="lbl">
					<label for="vision">{m.settings_color_vision_label()}</label>
					<p class="hint">{m.settings_color_vision_help()}</p>
				</div>
				<div class="ctl"><Select id="vision" options={visionOptions} value={vision} onchange={(v) => setVision(v?.target ? v.target.value : v)} /></div>
			</div>
			{#if storageError}<p class="warn" role="status">{m.settings_color_vision_storage_error()}</p>{/if}
		</div>
	</section>

	<section aria-labelledby="s-notifications">
		<h2 id="s-notifications">{m.settings_notifications_title()}</h2>
		<div class="rows">
			<div class="row">
				<div class="lbl">
					<p>{m.settings_notifications_text()}</p>
					<p class="hint">{m.settings_notifications_smtp()}</p>
				</div>
				<Button size="sm" icon="mail" href={href('/services')}>{m.settings_notifications_gmail()}</Button>
			</div>
		</div>
	</section>

	<section aria-labelledby="s-developer">
		<h2 id="s-developer">{m.settings_developer_title()}</h2>
		<div class="rows">
			<div class="row">
				<span class="lbl">{m.settings_developer_api()}</span>
				<span class="val mono">{api || m.settings_developer_not_set()}</span>
			</div>
			{#if api}
				<div class="row">
					<span class="lbl">{m.settings_developer_about()}</span>
					<a class="val mono" href="{api}/about.json" target="_blank" rel="noreferrer">{api}/about.json</a>
				</div>
				<div class="row">
					<span class="lbl">{m.settings_developer_swagger()}</span>
					<a class="val mono" href="{api}/swagger" target="_blank" rel="noreferrer">{api}/swagger</a>
				</div>
			{/if}
		</div>
	</section>

	<section aria-labelledby="s-about">
		<h2 id="s-about">{m.settings_about_title()}</h2>
		<div class="rows">
			<div class="row">
				<span class="lbl">{m.settings_about_version()}</span>
				<span class="val mono">{pkg.version}</span>
			</div>
			<div class="row">
				<p class="lbl hint">{m.settings_about_team()} {m.settings_about_source()}</p>
			</div>
		</div>
	</section>
</div>

<style>
	.page {
		gap: var(--space-8);
	}
	h2 {
		margin: 0 0 var(--space-2);
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
		color: var(--text-1);
	}
	.rows {
		border-top: 1px solid var(--line);
	}
	.row {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		justify-content: space-between;
		gap: var(--space-2) var(--space-6);
		min-height: 48px;
		padding: var(--space-2) 0;
		border-bottom: 1px solid var(--line);
		font-size: var(--text-sm);
	}
	.lbl {
		color: var(--text-1);
		min-width: 0;
		flex: 1 1 280px;
		max-width: 56ch;
	}
	.lbl p,
	p {
		margin: 0;
	}
	.hint {
		color: var(--text-3);
		font-size: var(--text-xs);
	}
	.lbl label {
		color: var(--text-1);
	}
	.val {
		color: var(--text-2);
		font-size: var(--text-xs);
		overflow-wrap: anywhere;
		text-align: end;
	}
	a.val {
		color: var(--text-2);
	}
	.ctl {
		flex: 0 0 240px;
	}
	.warn {
		padding: var(--space-2) 0;
		color: var(--warning);
		font-size: var(--text-xs);
	}
</style>

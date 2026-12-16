<script>
	import Icon from './Icon.svelte';
	import { loadBrandPath, luminance } from './brand-icons.js';

	/**
	 * @type {{
	 *   service?: { name?: string, display_name?: string, icon?: string|null, color?: string|null, category?: string } | null,
	 *   icon?: string|null, color?: string|null, name?: string,
	 *   size?: 'xs'|'sm'|'md'|'lg'|'xl'|number, plain?: boolean, label?: string, class?: any
	 * }}
	 * Brand mark (simple-icons slug, lazy-loaded) on a tile tinted with the service color.
	 * Falls back to a category icon, then to a monogram. Decorative unless `label` is given.
	 */
	let { service, icon, color, name, size = 'md', plain = false, label, class: className } = $props();

	const SIZES = { xs: 20, sm: 24, md: 32, lg: 40, xl: 48 };
	const CATEGORY_ICONS = { time: 'clock', logic: 'git-branch', utility: 'box', data: 'database', finance: 'activity' };
	const SERVICE_ICONS = { core: 'code', timer: 'clock', webhook: 'webhook', http: 'globe', rss: 'rss', email: 'mail' };

	const slug = $derived(icon ?? service?.icon ?? null);
	const brandColor = $derived(color ?? service?.color ?? null);
	const title = $derived(name ?? service?.display_name ?? service?.name ?? '');
	const px = $derived(typeof size === 'number' ? size : (SIZES[size] ?? 32));
	const glyph = $derived(Math.round(px * 0.55));
	const fallbackIcon = $derived(SERVICE_ICONS[service?.name] ?? CATEGORY_ICONS[service?.category] ?? null);
	const lum = $derived(luminance(brandColor ?? ''));
	const monogram = $derived(
		title
			.replace(/[^\p{L}\p{N} ]/gu, '')
			.split(' ')
			.filter(Boolean)
			.slice(0, 2)
			.map((word) => word[0])
			.join('')
			.toUpperCase() || '?'
	);

	let path = $state(/** @type {string|null|undefined} */ (undefined));

	$effect(() => {
		const current = slug;
		path = undefined;
		if (!current) {
			path = null;
			return;
		}
		let cancelled = false;
		loadBrandPath(current).then((result) => {
			if (!cancelled) path = result;
		});
		return () => (cancelled = true);
	});
</script>

<span
	class={['service-icon', { plain, 'brand-dark': lum < 0.06, 'brand-light': lum > 0.8 }, className]}
	style:--brand={brandColor ?? 'var(--text-2)'}
	style:--px="{px}px"
	role={label ? 'img' : undefined}
	aria-label={label}
	aria-hidden={label ? undefined : 'true'}
>
	{#if path}
		<svg viewBox="0 0 24 24" width={glyph} height={glyph} aria-hidden="true" focusable="false"><path d={path} /></svg>
	{:else if path === null && fallbackIcon}
		<Icon name={fallbackIcon} size={glyph} />
	{:else if path === null}
		<span class="monogram">{monogram}</span>
	{/if}
</span>

<style>
	.service-icon {
		--fill: var(--brand);
		display: inline-flex;
		align-items: center;
		justify-content: center;
		flex: none;
		width: var(--px);
		height: var(--px);
		border-radius: calc(var(--px) * 0.26);
		/* neutral tile with a hairline: only the glyph carries the brand color */
		background: var(--surface-3);
		box-shadow: inset 0 0 0 1px var(--line);
		color: var(--fill);
	}

	.plain {
		background: none;
		box-shadow: none;
	}

	/* Very dark brand colors (GitHub #181717…) on the dark theme, very light ones on the light theme */
	:global(:root:not([data-theme='light'])) .brand-dark {
		--fill: var(--text-1);
		background: var(--surface-3);
	}

	:global(:root[data-theme='light']) .brand-light {
		--fill: var(--text-1);
		background: var(--surface-3);
	}

	svg {
		fill: var(--fill);
	}

	.monogram {
		font-size: calc(var(--px) * 0.4);
		font-weight: var(--weight-medium);
		line-height: 1;
	}
</style>

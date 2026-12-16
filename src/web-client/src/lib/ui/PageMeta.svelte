<script>
	import { m } from '#lib/paraglide/messages.js';
	import { pageMeta } from '#lib/state/page-meta.svelte.js';

	/**
	 * @type {{ title: string, breadcrumbs?: Array<{ label: string, href?: string }>,
	 *   actions?: import('svelte').Snippet, fullBleed?: boolean }}
	 * Renders nothing in place: sets the (app) top bar title, breadcrumbs and actions, and the <title>.
	 * Use once per page, at the top of the markup.
	 */
	let { title, breadcrumbs = [], actions, fullBleed = false } = $props();

	// Identifies this page's values, so a page leaving late never clears the next page's header.
	const owner = {};

	$effect.pre(() => {
		pageMeta.title = title;
		pageMeta.breadcrumbs = breadcrumbs;
		pageMeta.actions = actions ?? null;
		pageMeta.fullBleed = fullBleed;
		pageMeta.owner = owner;
	});

	$effect(() => () => {
		if (pageMeta.owner === owner) pageMeta.reset();
	});
</script>

<svelte:head>
	<title>{title ? `${title} – ${m.common_app_name()}` : m.common_app_name()}</title>
</svelte:head>

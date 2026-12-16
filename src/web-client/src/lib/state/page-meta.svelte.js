// What the (app) top bar shows for the current page. Pages do not write it directly:
// they render <PageMeta title=... breadcrumbs=... actions={snippet} /> from #lib/ui.
class PageMetaState {
	title = $state('');
	/** @type {Array<{ label: string, href?: string }>} */
	breadcrumbs = $state.raw([]);
	/** @type {import('svelte').Snippet | null} */
	actions = $state.raw(null);
	/** True on full-bleed pages (canvas): the layout drops page padding and scroll. */
	fullBleed = $state(false);
	/** Set by the PageMeta instance that wrote these values (not reactive). */
	owner = null;

	reset() {
		this.owner = null;
		this.title = '';
		this.breadcrumbs = [];
		this.actions = null;
		this.fullBleed = false;
	}
}

export const pageMeta = new PageMetaState();

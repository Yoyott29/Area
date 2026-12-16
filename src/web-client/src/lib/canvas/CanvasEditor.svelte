<script>
	import { untrack } from 'svelte';
	import { beforeNavigate, goto } from '$app/navigation';
	import { m } from '#lib/paraglide/messages.js';
	import { createWorkflow, getWorkflow, updateWorkflow } from '#lib/api/workflows.js';
	import { errorMessage, isAbortError } from '#lib/api/client.js';
	import { href } from '#lib/nav.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import RunTimeline from '#lib/runs/RunTimeline.svelte';
	import { Drawer, ErrorState, PageMeta, Skeleton } from '#lib/ui';
	import NodePicker from '#lib/workflow/NodePicker.svelte';
	import WorkflowSettings from '#lib/workflow/WorkflowSettings.svelte';
	import { newDefinition } from '#lib/workflow/model.js';
	import { CanvasEditor, setEditor, titleOf } from './editor.svelte.js';
	import FlowCanvas from './FlowCanvas.svelte';
	import Inspector from './Inspector.svelte';
	import Palette from './Palette.svelte';
	import Toolbar from './Toolbar.svelte';

	/** @type {{ id?: string | null }} `id` null/'new' creates a workflow. */
	let { id = null } = $props();

	const ed = new CanvasEditor();
	setEditor(ed);

	const workflowId = $derived(id && id !== 'new' ? id : null);
	let status = $state('loading');
	let loadError = $state.raw(null);
	let attempt = $state(0);
	let saving = $state(false);
	let paletteCollapsed = $state(typeof window !== 'undefined' && window.innerWidth < 1000);
	let nameEl = $state();
	let bypassGuard = false;

	$effect(() => {
		catalog.load();
		connections.load();
	});

	$effect(() => {
		void attempt;
		if (!workflowId) {
			untrack(() => ed.load(newDefinition(), { id: null }));
			status = 'ready';
			return;
		}
		const controller = new AbortController();
		status = 'loading';
		loadError = null;
		getWorkflow(workflowId, controller.signal)
			.then((area) => {
				untrack(() => ed.load(area.definition, { id: area.id, name: area.name, enabled: !!area.enabled }));
				status = 'ready';
			})
			.catch((error) => {
				if (isAbortError(error)) return;
				loadError = error;
				status = 'error';
			});
		return () => controller.abort();
	});

	$effect(() => () => ed.dispose());

	// Server errors belong to the version that was sent; drop them as soon as the graph changes.
	$effect(() => {
		void ed.json;
		untrack(() => {
			if (Object.keys(ed.serverErrors).length) ed.serverErrors = {};
		});
	});

	beforeNavigate((nav) => {
		if (!ed.dirty || bypassGuard || status !== 'ready') return;
		if (nav.type === 'leave' || !confirm(m.wf_leave_confirm())) nav.cancel();
	});

	function focusNode(nodeId) {
		if (!nodeId) return;
		ed.select(nodeId);
		ed.flow?.reveal(nodeId);
	}

	async function save() {
		if (saving || status !== 'ready') return;
		ed.showIssues = true;
		ed.serverErrors = {};
		if (!ed.name.trim()) {
			toast.error(m.wf_error_name());
			nameEl?.focus();
			return;
		}
		if (ed.issues.length) {
			toast.error(m.wf_save_invalid(), { description: ed.issues[0].message });
			const first = ed.issues.find((issue) => issue.nodeId && ed.byId.has(issue.nodeId));
			if (first) focusNode(first.nodeId);
			else if (!ed.hasTrigger) ed.openPicker('trigger');
			return;
		}
		saving = true;
		const sent = ed.payload;
		const name = ed.name.trim();
		try {
			if (ed.id) {
				await updateWorkflow(ed.id, name, sent);
				ed.markSaved();
				toast.success(m.wf_saved());
			} else {
				const created = await createWorkflow(name, sent);
				ed.markSaved();
				bypassGuard = true;
				toast.success(m.wf_created());
				await goto(href(`/editor/${created.id}`), { replaceState: true });
			}
		} catch (error) {
			if (error?.isValidation) {
				const node = ed.applyServerErrors(error.fieldErrors, sent);
				const general = Object.values(ed.serverErrors).flatMap((entry) => entry.general)[0];
				toast.error(m.wf_save_rejected(), general ? { description: general } : undefined);
				focusNode(node);
			} else {
				toast.error(m.wf_save_failed(), { description: errorMessage(error) });
			}
		} finally {
			saving = false;
		}
	}

	function onpick(type) {
		const { kind, from, branch } = ed.picker;
		ed.addNode(type, kind === 'trigger' ? {} : { from: from ?? undefined, branch: branch ?? undefined });
	}

	function onkeydown(event) {
		if (status !== 'ready') return;
		const mod = event.ctrlKey || event.metaKey;
		const key = event.key.toLowerCase();
		if (mod && key === 's') {
			event.preventDefault();
			save();
			return;
		}
		const target = event.target instanceof Element ? event.target : null;
		if (target?.closest('input, textarea, select, dialog, [contenteditable="true"], .cm-editor, [role="dialog"], [role="menu"]')) return;
		if (event.altKey) return;
		if (mod && key === 'd') {
			event.preventDefault();
			ed.duplicate();
		} else if (!mod && (event.key === 'Delete' || event.key === 'Backspace')) {
			// Only from the canvas (or nowhere in particular), never from a button elsewhere.
			if (target && target !== document.body && !target.closest('.svelte-flow')) return;
			if (!ed.selectedIds.length && !ed.flowEdges.some((edge) => edge.selected)) return;
			event.preventDefault();
			ed.deleteSelection();
		} else if (!mod && key === 'f') {
			event.preventDefault();
			ed.flow?.fitView();
		} else if (event.key === 'Escape') {
			ed.deselect();
		}
	}

	const crumbs = $derived([{ label: m.nav_workflows(), href: href('/workflows') }, { label: ed.id ? ed.name || m.workflows_edit_title() : m.workflows_new_title() }]);
</script>

<svelte:window {onkeydown} />

<PageMeta title={m.editor_title()} breadcrumbs={crumbs} fullBleed />

<div class="editor">
	{#if status === 'loading'}
		<div class="skeleton" aria-busy="true" aria-label={m.common_loading()}>
			<Skeleton height="52px" />
			<Skeleton height="100%" />
		</div>
	{:else if status === 'error'}
		<div class="center"><ErrorState error={loadError} onretry={() => attempt++} /></div>
	{:else}
		<Toolbar onsave={save} {saving} bind:name={nameEl} />
		<div class={['body', { selected: ed.selectedIds.length > 0 }]}>
			<Palette bind:collapsed={paletteCollapsed} />
			<div class="stage"><FlowCanvas /></div>
			{#if ed.selectedIds.length > 0}<Inspector />{/if}
		</div>

		<NodePicker bind:open={ed.picker.open} kind={ed.picker.kind} {onpick} />

		<Drawer bind:open={ed.settingsOpen} title={m.wf_settings_title()} width="380px">
			<WorkflowSettings bind:settings={ed.settings} />
		</Drawer>

		<Drawer bind:open={ed.runOpen} title={m.editor_run_title()} width="560px">
			{#if ed.run}<RunTimeline run={ed.run} />{/if}
		</Drawer>
	{/if}
</div>

<style>
	.editor {
		display: flex;
		flex-direction: column;
		height: 100%;
		min-height: 0;
	}
	.body {
		position: relative;
		display: flex;
		flex: 1;
		min-height: 0;
	}
	.stage {
		flex: 1;
		min-width: 0;
		min-height: 0;
	}
	.skeleton {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		height: 100%;
		padding: var(--space-2);
	}
	.center {
		display: grid;
		place-items: center;
		height: 100%;
		padding: var(--space-6);
	}
	@media (max-width: 1000px) {
		.body :global(.palette:not(.collapsed)) {
			position: absolute;
			inset: 0 auto 0 0;
			z-index: var(--z-sticky);
			width: min(300px, 86%);
			box-shadow: var(--shadow-lg);
		}
		.body :global(.inspector) {
			position: absolute;
			inset: 0 0 0 auto;
			z-index: var(--z-sticky);
			width: min(380px, 100%);
			box-shadow: var(--shadow-lg);
			translate: 100% 0;
		}
		.body.selected :global(.inspector) {
			translate: 0 0;
		}
	}
</style>

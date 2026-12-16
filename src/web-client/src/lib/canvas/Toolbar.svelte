<script>
	import { m } from '#lib/paraglide/messages.js';
	import { patchWorkflow } from '#lib/api/workflows.js';
	import { errorMessage } from '#lib/api/client.js';
	import { href } from '#lib/nav.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { Badge, Button, IconButton, Input, Menu, StatusPill, Switch } from '#lib/ui';
	import { getEditor, titleOf } from './editor.svelte.js';

	/** @type {{ onsave: () => void, saving: boolean, name?: HTMLInputElement }} */
	let { onsave, saving, name = $bindable() } = $props();

	const ed = getEditor();
	let toggling = $state(false);

	const nameInvalid = $derived(ed.showIssues && !ed.name.trim());
	const issueItems = $derived(
		ed.issues.map((issue) => {
			const node = issue.nodeId ? ed.byId.get(issue.nodeId) : null;
			return {
				label: node ? `${titleOf(node)} · ${issue.message}` : issue.message,
				icon: 'alert-circle',
				onselect: () => {
					ed.showIssues = true;
					if (node) {
						ed.select(node.id);
						ed.flow?.reveal(node.id);
					} else if (!ed.hasTrigger) ed.openPicker('trigger');
				}
			};
		})
	);

	async function toggle(next) {
		if (!ed.id) return;
		toggling = true;
		try {
			const area = await patchWorkflow(ed.id, { enabled: next });
			ed.enabled = area.enabled ?? next;
			toast.success(ed.enabled ? m.editor_enabled_on() : m.editor_enabled_off());
		} catch (error) {
			ed.enabled = !next;
			toast.error(m.editor_enabled_failed(), { description: errorMessage(error) });
		} finally {
			toggling = false;
		}
	}
</script>

<div class="toolbar" role="toolbar" aria-label={m.editor_toolbar()}>
	<div class="name">
		<Input bind:value={ed.name} bind:element={name} size="md" invalid={nameInvalid} aria-label={m.wf_name()} placeholder={m.wf_name_placeholder()} maxlength="80" />
	</div>
	<span class="state" aria-live="polite">
		{#if ed.dirty}<Badge tone="warning" dot>{m.wf_unsaved()}</Badge>{:else if ed.id}<Badge tone="neutral" icon="check">{m.wf_saved_state()}</Badge>{/if}
	</span>

	{#if ed.id}
		<Switch size="sm" checked={ed.enabled} disabled={toggling} aria-label={m.editor_enabled()} label={ed.enabled ? m.common_status_enabled() : m.common_status_paused()} onchange={toggle} />
	{/if}

	<span class="spacer"></span>

	{#if ed.issues.length}
		<Menu items={issueItems} label={m.editor_issues({ count: ed.issues.length })} text={m.editor_issues({ count: ed.issues.length })} icon="alert-triangle" variant="secondary" size="md" align="end" />
	{:else if ed.nodes.length}
		<Badge tone="neutral" icon="check-circle">{m.editor_valid()}</Badge>
	{/if}

	{#if ed.run}
		<button type="button" class="lastrun" onclick={() => (ed.runOpen = true)} aria-label={m.editor_run_open()}>
			<StatusPill status={ed.run.status} size="sm" />
		</button>
	{/if}

	<IconButton icon="layers" label={m.editor_tidy()} onclick={() => ed.tidy()} />
	<IconButton icon="maximize" label={m.editor_fit()} onclick={() => ed.flow?.fitView()} />
	<IconButton icon="sliders" label={m.wf_settings_title()} onclick={() => (ed.settingsOpen = true)} />
	{#if ed.id}
		<IconButton icon="list" label={m.editor_simple_view()} href={href(`/workflows/${ed.id}/edit`)} />
		<IconButton icon="external-link" label={m.editor_workflow_page()} href={href(`/workflows/${ed.id}`)} />
		<Button variant="secondary" icon="play" loading={ed.testing} disabled={ed.dirty || ed.testing} title={ed.dirty ? m.wf_test_save_first() : undefined} onclick={() => ed.runTest()}>{m.wf_test_run()}</Button>
	{/if}
	<Button variant="primary" icon="save" loading={saving} onclick={onsave}>{saving ? m.common_saving() : m.common_save()}</Button>
</div>

<style>
	.toolbar {
		display: flex;
		align-items: center;
		flex-wrap: wrap;
		gap: var(--space-2);
		padding: var(--space-2) var(--space-4);
		border-bottom: 1px solid var(--line);
		background: var(--surface-1);
	}
	.name {
		width: min(320px, 100%);
	}
	.spacer {
		flex: 1;
	}
	.lastrun {
		padding: 0;
		border: 0;
		background: none;
		cursor: pointer;
		border-radius: var(--radius-full);
	}
</style>

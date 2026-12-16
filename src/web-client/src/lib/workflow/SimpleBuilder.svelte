<script>
	import { tick } from 'svelte';
	import { beforeNavigate, goto } from '$app/navigation';
	import { page } from '$app/state';
	import { m } from '#lib/paraglide/messages.js';
	import { createWorkflow, getWorkflow, runWorkflowNow, updateWorkflow } from '#lib/api/workflows.js';
	import { errorMessage, isAbortError } from '#lib/api/client.js';
	import { href } from '#lib/nav.js';
	import { catalog, CONDITION_TYPE } from '#lib/state/catalog.svelte.js';
	import { connections } from '#lib/state/connections.svelte.js';
	import { toast } from '#lib/state/toasts.svelte.js';
	import { Badge, Button, EmptyState, ErrorState, Field, Icon, IconButton, Input, PageMeta, Skeleton, Switch } from '#lib/ui';
	import ConditionEditor from './ConditionEditor.svelte';
	import { MediaQuery } from 'svelte/reactivity';
	import NodeCard from './NodeCard.svelte';
	import NodePicker from './NodePicker.svelte';
	import ParamsForm from './ParamsForm.svelte';
	import WorkflowSettings from './WorkflowSettings.svelte';
	import { defaultParams, fromAny, mapServerErrors, newDefinition, newRule, normalizeCondition, toDefinition, uid, upstreamNodes, validateLocal } from './model.js';
	import { defToSimple, simpleToDef } from './simple.js';

	const narrow = new MediaQuery('max-width: 640px');

	/** @type {{ id?: string }} Without `id`: creates a workflow; with `id`: edits it. */
	let { id } = $props();

	const blank = () => ({
		settings: { ...newDefinition().settings },
		trigger: { id: 'trigger', type: '', params: {} },
		pre: [],
		condition: null,
		thenList: [],
		elseList: []
	});

	let status = $state('loading');
	let loadError = $state.raw(null);
	let complex = $state(null);
	let name = $state('');
	let s = $state(blank());
	let savedJson = $state('');
	let saving = $state(false);
	let testing = $state(false);
	let showIssues = $state(false);
	let serverErrors = $state.raw({});
	let bypassGuard = false;
	let picker = $state({ open: false, kind: 'action', target: 'pre' });
	let attempt = $state(0);

	const def = $derived(simpleToDef(s));
	const payload = $derived(toDefinition(def));
	const json = $derived(JSON.stringify([name, payload]));
	const dirty = $derived(json !== savedJson);
	const issues = $derived(validateLocal(def, catalog));
	const shown = $derived(showIssues ? issues : []);

	$effect(() => {
		catalog.load();
		connections.load();
	});

	$effect(() => {
		void attempt;
		if (!id) {
			status = 'ready';
			savedJson = JSON.stringify(['', toDefinition(simpleToDef(blank()))]);
			presetFromUrl();
			return;
		}
		const controller = new AbortController();
		status = 'loading';
		loadError = null;
		complex = null;
		getWorkflow(id, controller.signal)
			.then((area) => {
				const result = defToSimple(fromAny(area.definition));
				name = area.name;
				if (!result.ok) {
					complex = result.reason;
					status = 'complex';
					return;
				}
				s = result.state;
				savedJson = JSON.stringify([name, toDefinition(simpleToDef(s))]);
				status = 'ready';
			})
			.catch((error) => {
				if (isAbortError(error)) return;
				loadError = error;
				status = 'error';
			});
		return () => controller.abort();
	});

	// Server errors belong to the version that was sent; drop them as soon as the form changes.
	$effect(() => {
		void json;
		serverErrors = {};
	});

	beforeNavigate((nav) => {
		if (!dirty || bypassGuard || status !== 'ready') return;
		if (nav.type === 'leave' || !confirm(m.wf_leave_confirm())) nav.cancel();
	});

	// /workflows/new?trigger=type or ?action=type (links from the Services page) pre-fill the builder.
	async function presetFromUrl() {
		const trigger = page.url.searchParams.get('trigger');
		const action = page.url.searchParams.get('action');
		if (!trigger && !action) return;
		await catalog.load();
		const params = (type) => defaultParams(catalog.findNode(type)?.node?.params);
		if (trigger && catalog.findNode(trigger)) s.trigger = { id: 'trigger', type: trigger, params: params(trigger) };
		if (action && catalog.findNode(action)) s.pre.push({ id: uid(action, ['trigger']), type: action, params: params(action) });
	}

	/* ---------- helpers ---------- */

	const allIds = () => ['trigger', ...s.pre.map((x) => x.id), ...(s.condition ? [s.condition.id] : []), ...s.thenList.map((x) => x.id), ...s.elseList.map((x) => x.id)];
	const upstream = (nodeId) => upstreamNodes(def, nodeId);
	const nodeIssues = (nodeId) => shown.filter((issue) => issue.nodeId === nodeId);

	function fieldErrors(nodeId) {
		const out = {};
		for (const issue of nodeIssues(nodeId)) if (issue.key) (out[issue.key] ??= []).push(issue.message);
		for (const [key, messages] of Object.entries(serverErrors[nodeId]?.fields ?? {})) (out[key] ??= []).push(...messages);
		return out;
	}
	function conditionErrors(nodeId) {
		return Object.entries(fieldErrors(nodeId)).flatMap(([key, messages]) => messages.map((message) => ({ key, message })));
	}
	function generalErrors(nodeId) {
		return [...nodeIssues(nodeId).filter((issue) => !issue.key).map((issue) => issue.message), ...(serverErrors[nodeId]?.general ?? [])];
	}
	function nodeStatus(node) {
		if (!node.type) return 'idle';
		const bad = issues.some((issue) => issue.nodeId === node.id) || Object.keys(serverErrors[node.id]?.fields ?? {}).length > 0;
		return bad ? (showIssues || serverErrors[node.id] ? 'invalid' : 'idle') : 'valid';
	}
	const summary = $derived.by(() => {
		const lines = [];
		const label = (nodeId) => def.nodes.find((n) => n.id === nodeId);
		for (const issue of shown) if (!issue.key && !issue.nodeId) lines.push(issue.message);
		for (const [nodeId, errs] of Object.entries(serverErrors)) {
			for (const message of errs.general) lines.push(nodeId && label(nodeId) ? `${nodeId}: ${message}` : message);
		}
		return lines;
	});
	const nameError = $derived(showIssues && !name.trim() ? m.wf_error_name() : undefined);

	function paramsOf(type) {
		return catalog.findNode(type)?.node.params ?? { properties: {} };
	}

	function openPicker(target, kind = 'action') {
		picker = { open: true, kind, target };
	}

	function onPick(type) {
		if (picker.target === 'trigger') {
			s.trigger.type = type;
			s.trigger.params = defaultParams(paramsOf(type));
			return;
		}
		const list = picker.target;
		s[list].push({ id: uid(type, allIds()), type, params: defaultParams(paramsOf(type)) });
	}

	function move(list, index, delta) {
		const target = index + delta;
		if (target < 0 || target >= s[list].length) return;
		const [item] = s[list].splice(index, 1);
		s[list].splice(target, 0, item);
	}

	function remove(list, index) {
		s[list].splice(index, 1);
	}

	function setCondition(on) {
		if (on) {
			const id = uid('condition', allIds());
			s.condition = { id, params: normalizeCondition({ rules: [newRule(firstRef(), 'contains', '')] }) };
			return;
		}
		if ((s.thenList.length || s.elseList.length) && !confirm(m.wf_condition_remove_confirm())) return;
		s.condition = null;
		s.thenList = [];
		s.elseList = [];
	}

	/** A sensible left value: the first output of the trigger. */
	function firstRef() {
		const output = catalog.findNode(s.trigger.type)?.node.outputs?.[0];
		return output ? `{{trigger.${output.key}}}` : '';
	}

	async function save() {
		if (saving || status !== 'ready') return;
		showIssues = true;
		serverErrors = {};
		if (!name.trim() || issues.length) {
			toast.error(m.wf_save_invalid());
			await tick();
			document.querySelector('[aria-invalid="true"], .node.invalid, .name-field [aria-invalid]')?.scrollIntoView({ block: 'center', behavior: 'smooth' });
			return;
		}
		saving = true;
		const sent = payload;
		try {
			if (id) {
				await updateWorkflow(id, name.trim(), sent);
				savedJson = json;
				toast.success(m.wf_saved(), { action: { label: m.wf_view(), onclick: () => goto(href(`/workflows/${id}`)) } });
			} else {
				const created = await createWorkflow(name.trim(), sent);
				savedJson = json;
				bypassGuard = true;
				toast.success(m.wf_created());
				await goto(href(`/workflows/${created.id}`));
			}
		} catch (error) {
			if (error?.isValidation) {
				serverErrors = mapServerErrors(error.fieldErrors, sent);
				toast.error(m.wf_save_rejected());
				await tick();
				document.querySelector('[aria-invalid="true"], .node.invalid')?.scrollIntoView({ block: 'center', behavior: 'smooth' });
			} else {
				toast.error(m.wf_save_failed(), { description: errorMessage(error) });
			}
		} finally {
			saving = false;
		}
	}

	async function test() {
		if (!id || testing) return;
		testing = true;
		try {
			await runWorkflowNow(id);
			toast.success(m.wf_test_started(), { action: { label: m.wf_test_view(), onclick: () => goto(href(`/workflows/${id}`)) } });
		} catch (error) {
			toast.error(m.wf_test_failed(), { description: errorMessage(error) });
		} finally {
			testing = false;
		}
	}

	function onkeydown(event) {
		if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
			event.preventDefault();
			save();
		}
	}

	const crumbs = $derived([{ label: m.nav_workflows(), href: href('/workflows') }, { label: id ? name || m.workflows_edit_title() : m.workflows_new_title() }]);
</script>

<svelte:window {onkeydown} />

<PageMeta title={id ? m.workflows_edit_title() : m.workflows_new_title()} breadcrumbs={crumbs}>
	{#snippet actions()}
		{#if id}
			<IconButton variant="ghost" icon="canvas" label={m.wf_open_canvas()} href={href(`/editor/${id}`)} />
			{#if narrow.current}
				<IconButton variant="secondary" icon="play" label={m.wf_test_run()} loading={testing} disabled={dirty || status !== 'ready'} onclick={test} />
			{:else}
				<Button variant="secondary" icon="play" loading={testing} disabled={dirty || status !== 'ready'} title={dirty ? m.wf_test_save_first() : undefined} onclick={test}>{m.wf_test_run()}</Button>
			{/if}
		{/if}
		{#if narrow.current}
			<IconButton variant="primary" icon="save" label={m.common_save()} loading={saving} disabled={status !== 'ready'} onclick={save} />
		{:else}
			<Button variant="primary" icon="save" loading={saving} disabled={status !== 'ready'} onclick={save}>{saving ? m.common_saving() : m.common_save()}</Button>
		{/if}
	{/snippet}
</PageMeta>

{#snippet stepList(list, tone)}
	{#each s[list] as step, i (step.id)}
		{#if i > 0}<div class="mini-wire" aria-hidden="true"></div>{/if}
		<NodeCard type={step.type} {tone} status={nodeStatus(step)} collapsible>
			{#snippet actions()}
				<IconButton icon="chevron-up" label={m.wf_move_up()} size="sm" disabled={i === 0} onclick={() => move(list, i, -1)} />
				<IconButton icon="chevron-down" label={m.wf_move_down()} size="sm" disabled={i === s[list].length - 1} onclick={() => move(list, i, 1)} />
				<IconButton icon="trash" label={m.wf_remove_step()} size="sm" onclick={() => remove(list, i)} />
			{/snippet}
			{#each generalErrors(step.id) as message (message)}<p class="gen" role="alert">{message}</p>{/each}
			<ParamsForm schema={paramsOf(step.type)} bind:value={step.params} errors={fieldErrors(step.id)} upstream={upstream(step.id)} />
		</NodeCard>
	{/each}
{/snippet}

<div class="page builder">
	{#if status === 'loading'}
		<div class="stack" aria-busy="true">
			<Skeleton height="56px" />
			<Skeleton height="180px" />
			<Skeleton height="120px" />
		</div>
	{:else if status === 'error'}
		<ErrorState error={loadError} onretry={() => attempt++} />
	{:else if status === 'complex'}
		<EmptyState icon="canvas" title={m.wf_complex_title()} description={complex === 'conditions' ? m.wf_complex_conditions() : m.wf_complex_merge()}>
			{#snippet action()}
				<Button variant="primary" icon="canvas" href={href(`/editor/${id}`)}>{m.wf_open_canvas()}</Button>
			{/snippet}
		</EmptyState>
	{:else}
		<div class="layout">
			<ol class="flow">
				{#if summary.length}
					<li class="alert" role="alert">
						<Icon name="alert-triangle" size={16} />
						<ul>{#each summary as line (line)}<li>{line}</li>{/each}</ul>
					</li>
				{/if}

				<!-- WHEN -->
				<li class="stage">
					<div class="rail"><span class="pin accent"><Icon name="zap" size={16} /></span><span class="wire"></span></div>
					<div class="content">
						<h2 class="label"><span class="kw">{m.wf_when()}</span> {m.wf_when_hint()}</h2>
						{#if s.trigger.type}
							<NodeCard type={s.trigger.type} tone="trigger" status={nodeStatus(s.trigger)} collapsible>
								{#snippet actions()}
									<Button variant="ghost" size="sm" onclick={() => openPicker('trigger', 'trigger')}>{m.wf_change()}</Button>
								{/snippet}
								{#each generalErrors('trigger') as message (message)}<p class="gen" role="alert">{message}</p>{/each}
								<ParamsForm schema={paramsOf(s.trigger.type)} bind:value={s.trigger.params} errors={fieldErrors('trigger')} upstream={[]} />
							</NodeCard>
						{:else}
							<button type="button" class={['empty-slot accent', { bad: shown.some((i) => i.nodeId === 'trigger') }]} onclick={() => openPicker('trigger', 'trigger')}>
								<Icon name="plus" size={18} />
								<span><strong>{m.wf_choose_trigger()}</strong><small>{m.wf_choose_trigger_hint()}</small></span>
							</button>
							{#if shown.some((i) => i.nodeId === 'trigger')}<p class="gen" role="alert">{m.wf_error_trigger_missing()}</p>{/if}
						{/if}
					</div>
				</li>

				<!-- ALWAYS / DO -->
				<li class="stage">
					<div class="rail"><span class="pin"><Icon name="send" size={16} /></span><span class="wire"></span></div>
					<div class="content">
						<h2 class="label"><span class="kw">{s.condition ? m.wf_always() : m.wf_do()}</span> {s.condition ? m.wf_always_hint() : m.wf_do_hint()}</h2>
						<div class="list">
							{@render stepList('pre', 'default')}
							<Button variant="secondary" icon="plus" disabled={!s.trigger.type} onclick={() => openPicker('pre')}>{s.pre.length ? m.wf_add_another() : m.wf_add_action()}</Button>
						</div>
					</div>
				</li>

				<!-- IF -->
				<li class="stage">
					<div class="rail"><span class="pin logic"><Icon name="split" size={16} /></span><span class="wire" class:off={!s.condition}></span></div>
					<div class="content">
						<h2 class="label"><span class="kw logic">{m.wf_if()}</span> {m.wf_if_hint()}</h2>
						{#if s.condition}
							<NodeCard type={CONDITION_TYPE} tone="logic" label={m.wf_condition_title()} status={nodeStatus({ id: s.condition.id, type: CONDITION_TYPE })}>
								{#snippet actions()}
									<Button variant="ghost" size="sm" icon="trash" onclick={() => setCondition(false)}>{m.wf_condition_remove()}</Button>
								{/snippet}
								{#each generalErrors(s.condition.id) as message (message)}<p class="gen" role="alert">{message}</p>{/each}
								<ConditionEditor bind:value={s.condition.params} upstream={upstream(s.condition.id)} errors={conditionErrors(s.condition.id)} />
							</NodeCard>
						{:else}
							<div class="cond-off">
								<Switch checked={false} onchange={() => setCondition(true)} disabled={!s.trigger.type} label={m.wf_condition_add()} description={m.wf_condition_add_hint()} />
							</div>
						{/if}
					</div>
				</li>

				<!-- THEN / ELSE -->
				{#if s.condition}
					<li class="stage last">
						<div class="rail"><span class="pin fork"><Icon name="check" size={16} /></span></div>
						<div class="content">
							<div class="branches">
								<section class="branch then" aria-labelledby="b-then">
									<header>
										<Badge tone="then" icon="check">{m.common_branch_then()}</Badge>
										<h3 id="b-then">{m.wf_then_title()}</h3>
									</header>
									<div class="list">
										{@render stepList('thenList', 'then')}
										{#if s.thenList.length === 0}
											<p class="hint">{m.wf_then_empty()}</p>
										{/if}
										<Button variant="secondary" icon="plus" onclick={() => openPicker('thenList')}>{s.thenList.length ? m.wf_add_another() : m.wf_add_action()}</Button>
									</div>
								</section>
								<section class="branch else" aria-labelledby="b-else">
									<header>
										<Badge tone="else" icon="x">{m.common_branch_else()}</Badge>
										<h3 id="b-else">{m.wf_else_title()}</h3>
									</header>
									<div class="list">
										{@render stepList('elseList', 'else')}
										{#if s.elseList.length === 0}
											<button type="button" class="empty-slot else" onclick={() => openPicker('elseList')}>
												<Icon name="plus" size={18} />
												<span><strong>{m.wf_else_add()}</strong><small>{m.wf_else_empty()}</small></span>
											</button>
										{:else}
											<Button variant="secondary" icon="plus" onclick={() => openPicker('elseList')}>{m.wf_add_another()}</Button>
										{/if}
									</div>
								</section>
							</div>
						</div>
					</li>
				{/if}
			</ol>

			<aside class="side" aria-label={m.wf_side_title()}>
				<div class="panel">
					<div class="name-field">
						<Field label={m.wf_name()} error={nameError} required>
							<Input bind:value={name} placeholder={m.wf_name_placeholder()} maxlength="120" invalid={!!nameError} />
						</Field>
					</div>
					<div class="settings-box">
						<h3>{m.wf_settings_title()}</h3>
						<WorkflowSettings bind:settings={s.settings} />
					</div>
					<div class="state" aria-live="polite">
						{#if dirty}<Badge tone="warning" dot>{m.wf_unsaved()}</Badge>{:else if id}<Badge tone="neutral" icon="check">{m.wf_saved_state()}</Badge>{/if}
					</div>
					{#if !id}<p class="tip">{m.wf_canvas_tip()}</p>{/if}
				</div>
			</aside>
		</div>
	{/if}
</div>

<NodePicker bind:open={picker.open} kind={picker.kind} onpick={onPick} />

<style>
	.layout {
		display: grid;
		grid-template-columns: minmax(0, 1fr) 300px;
		gap: var(--space-6);
		align-items: start;
	}
	@media (max-width: 1000px) {
		.layout {
			grid-template-columns: 1fr;
		}
		.side {
			order: -1;
		}
	}
	.side {
		position: sticky;
		top: var(--space-6);
	}
	@media (max-width: 1000px) {
		.side {
			position: static;
		}
	}
	.panel {
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
		padding: var(--space-4);
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius);
	}
	.settings-box h3 {
		margin: 0 0 var(--space-3);
		font-size: var(--text-xs);
		color: var(--text-3);
		font-weight: var(--weight-medium);
	}
	.tip {
		margin: 0;
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.flow {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-direction: column;
	}
	.alert {
		display: flex;
		gap: var(--space-3);
		padding: var(--space-3) var(--space-4);
		margin-bottom: var(--space-5);
		background: var(--danger-soft);
		border: 1px solid var(--danger-line);
		border-radius: var(--radius);
		color: var(--danger);
		font-size: var(--text-sm);
	}
	.alert ul {
		margin: 0;
		padding: 0;
		list-style: none;
	}
	.stage {
		display: grid;
		grid-template-columns: 36px minmax(0, 1fr);
		gap: var(--space-4);
	}
	.content {
		padding-bottom: var(--space-6);
		min-width: 0;
	}
	.last .content {
		padding-bottom: 0;
	}
	.rail {
		display: flex;
		flex-direction: column;
		align-items: center;
	}
	.pin {
		display: inline-grid;
		place-items: center;
		width: 32px;
		height: 32px;
		flex: none;
		border-radius: var(--radius);
		background: var(--surface-2);
		border: 1px solid var(--line-strong);
		color: var(--text-2);
	}
	.pin.accent {
		border-color: var(--accent-line);
		color: var(--accent-text);
	}
	.pin.logic,
	.pin.fork {
		color: var(--text-2);
	}
	.wire {
		flex: 1;
		width: 0;
		margin-top: var(--space-1);
		border-left: 1px solid var(--line-strong);
	}
	.wire.off {
		opacity: 0.35;
	}
	.label {
		margin: 4px 0 var(--space-3);
		font-size: var(--text-sm);
		font-weight: var(--weight-regular, 400);
		color: var(--text-3);
		display: flex;
		align-items: baseline;
		gap: var(--space-2);
		flex-wrap: wrap;
	}
	.kw {
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
		color: var(--text-1);
	}
	.list {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		align-items: stretch;
	}
	.list > :global(button),
	.list > :global(a) {
		align-self: flex-start;
	}
	.mini-wire {
		height: var(--space-3);
		margin-left: var(--space-6);
		border-left: 1px solid var(--line);
	}
	.empty-slot {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		width: 100%;
		padding: var(--space-4);
		font: inherit;
		text-align: left;
		color: var(--text-2);
		background: transparent;
		border: 1px dashed var(--line-strong);
		border-radius: var(--radius);
		cursor: pointer;
		transition: border-color var(--dur-1) var(--ease-out), background-color var(--dur-1) var(--ease-out);
	}
	.empty-slot span {
		display: flex;
		flex-direction: column;
		gap: 2px;
	}
	.empty-slot small {
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.empty-slot strong {
		color: var(--text-1);
		font-weight: var(--weight-medium);
	}
	.empty-slot.accent:hover {
		border-color: var(--line-hover);
		background: var(--surface-1);
	}
	.empty-slot.bad {
		border-color: var(--danger-line);
	}
	.empty-slot.else {
		border-color: var(--line-strong);
	}
	.empty-slot.else:hover {
		border-style: solid;
	}
	.cond-off {
		padding: var(--space-3) var(--space-4);
		background: var(--surface-1);
		border: 1px solid var(--line);
		border-radius: var(--radius);
	}
	.branches {
		display: grid;
		grid-template-columns: repeat(2, minmax(0, 1fr));
		gap: var(--space-4);
	}
	@media (max-width: 760px) {
		.branches {
			grid-template-columns: 1fr;
		}
	}
	.branch {
		padding: var(--space-3);
		border: 1px solid var(--line);
		border-radius: var(--radius);
		background: var(--surface-1);
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
	}
	.branch header {
		display: flex;
		align-items: center;
		gap: var(--space-2);
	}
	.branch h3 {
		margin: 0;
		font-size: var(--text-sm);
		font-weight: var(--weight-regular, 400);
		color: var(--text-2);
	}
	.hint {
		margin: 0;
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.gen {
		margin: 0 0 var(--space-3);
		font-size: var(--text-sm);
		color: var(--danger);
	}
	.state {
		min-height: 22px;
	}
</style>

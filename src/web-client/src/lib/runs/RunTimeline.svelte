<script>
	import { m } from '#lib/paraglide/messages.js';
	import { catalog } from '#lib/state/catalog.svelte.js';
	import { formatDateTime, formatDuration, formatRelative } from '#lib/format.js';
	import { Badge, Icon, JsonView, ServiceIcon, StatusPill } from '#lib/ui';
	import { durationMs, failedStep, hasData } from './helpers.js';

	/** @type {{ run: any, showSummary?: boolean }} */
	let { run, showSummary = true } = $props();

	const steps = $derived(run.steps ?? []);
	const total = $derived(durationMs(run));
	const failed = $derived(failedStep(run));
	let open = $state({});

	function info(type) {
		const found = catalog.findNode(type);
		return {
			service: found?.service ?? { name: type?.split('.')[0] ?? '', display_name: type?.split('.')[0] ?? '' },
			title: found?.node?.name ?? type
		};
	}

	function toggle(key) {
		open = { ...open, [key]: !open[key] };
	}

	function notifyTarget(step) {
		const out = step.output;
		return out?.to ?? out?.recipient ?? out?.email ?? null;
	}

	const logsOf = (step) => (Array.isArray(step.output?.logs) ? step.output.logs : []);
</script>

<div class="timeline">
	{#if showSummary}
		<dl class="summary">
			<div>
				<dt>{m.workflows_run_event()}</dt>
				<dd class="mono truncate" title={run.eventKey}>{run.eventKey || '—'}</dd>
			</div>
			<div>
				<dt>{m.workflows_run_started()}</dt>
				<dd>{formatDateTime(run.createdAt, { timeStyle: 'medium' })}</dd>
			</div>
			<div>
				<dt>{m.workflows_run_finished()}</dt>
				<dd>{run.finishedAt ? formatDateTime(run.finishedAt, { timeStyle: 'medium' }) : '—'}</dd>
			</div>
			<div>
				<dt>{m.workflows_run_duration()}</dt>
				<dd class="tabular">{total != null ? formatDuration(total) : '—'}</dd>
			</div>
		</dl>
	{/if}

	{#if run.errorCode || failed}
		<div class="error-box" role="alert">
			<Icon name="alert-triangle" size={16} />
			<div>
				<p class="error-title">
					{#if failed}{m.workflows_run_failed_at({ node: failed.nodeId })}{:else}{m.workflows_run_error_code()}{/if}
				</p>
				{#if run.errorCode}<p class="mono code">{run.errorCode}</p>{/if}
				{#if failed?.errorMessage}<p class="msg">{failed.errorMessage}</p>{/if}
			</div>
		</div>
	{/if}

	{#if run.status === 'waiting_retry' && run.nextAttemptAt}
		<p class="note"><Icon name="retry" size={14} /> {m.workflows_run_waiting({ when: formatRelative(run.nextAttemptAt) })}</p>
	{/if}

	{#if hasData(run.triggerOutput)}
		<div class="trigger-out">
			<button type="button" class="toggle" aria-expanded={!!open.__trigger} onclick={() => toggle('__trigger')}>
				<Icon name={open.__trigger ? 'chevron-down' : 'chevron-right'} size={14} />
				{m.workflows_run_trigger_output()}
			</button>
			{#if open.__trigger}<JsonView value={run.triggerOutput} expandDepth={1} maxHeight="260px" />{/if}
		</div>
	{/if}

	{#if steps.length === 0}
		<p class="muted none">{m.workflows_run_no_steps()}</p>
	{:else}
		<ol class="steps" aria-label={m.workflows_run_timeline()}>
			{#each steps as step (step.nodeId)}
				{@const meta = info(step.nodeType)}
				{@const isNotify = step.nodeType === 'core.notify'}
				{@const logs = logsOf(step)}
				<li class="step" data-status={step.status}>
					<span class="marker" aria-hidden="true"><ServiceIcon service={meta.service} size="sm" /></span>
					<div class="body">
						<div class="head">
							<span class="name">{meta.title}</span>
							<span class="id mono">{step.nodeId}</span>
							<StatusPill status={step.status} size="sm" />
							{#if step.attempts > 1}<Badge tone="warning" size="sm" icon="retry">{m.workflows_run_attempts({ count: step.attempts })}</Badge>{/if}
							{#if step.nodeType === 'core.condition' && (step.output?.branch ?? step.output?.result != null)}
								{@const branch = step.output?.branch ?? (step.output?.result ? 'then' : 'else')}
								<Badge tone={branch === 'then' ? 'then' : 'else'} size="sm" icon="git-branch">{branch === 'then' ? m.common_branch_then() : m.common_branch_else()}</Badge>
							{/if}
							<span class="spacer"></span>
							{#if durationMs(step) != null}<span class="dur tabular subtle">{formatDuration(durationMs(step))}</span>{/if}
						</div>

						{#if isNotify && step.status === 'succeeded'}
							<p class="note"><Icon name="mail" size={14} /> {notifyTarget(step) ? m.workflows_run_notify_sent({ to: notifyTarget(step) }) : m.workflows_run_notify_sent_plain()}</p>
						{/if}

						{#if step.status === 'skipped'}
							<p class="subtle small">{m.workflows_run_skipped_text()}</p>
						{/if}

						{#if step.status === 'failed' || step.errorCode || step.errorMessage}
							<div class="error-box small" role="alert">
								<div>
									{#if step.errorCode}<p class="mono code">{step.errorCode}</p>{/if}
									{#if step.errorMessage}<p class="msg">{step.errorMessage}</p>{/if}
								</div>
							</div>
						{/if}

						{#if logs.length}
							<pre class="console" aria-label={m.workflows_run_console()}>{#each logs as line, i (i)}<span class="line"><span class="prompt">›</span> {line}
</span>{/each}</pre>
						{/if}

						{#if hasData(step.input) || hasData(step.output)}
							<div class="io">
								{#if hasData(step.input)}
									<button type="button" class="toggle" aria-expanded={!!open[step.nodeId + ':in']} onclick={() => toggle(step.nodeId + ':in')}>
										<Icon name={open[step.nodeId + ':in'] ? 'chevron-down' : 'chevron-right'} size={14} />{m.workflows_run_input()}
									</button>
								{/if}
								{#if hasData(step.output)}
									<button type="button" class="toggle" aria-expanded={!!open[step.nodeId + ':out']} onclick={() => toggle(step.nodeId + ':out')}>
										<Icon name={open[step.nodeId + ':out'] ? 'chevron-down' : 'chevron-right'} size={14} />{m.workflows_run_output()}
									</button>
								{/if}
							</div>
							{#if open[step.nodeId + ':in']}<JsonView value={step.input} expandDepth={1} maxHeight="240px" />{/if}
							{#if open[step.nodeId + ':out']}<JsonView value={step.output} expandDepth={1} maxHeight="240px" />{/if}
						{/if}
					</div>
				</li>
			{/each}
		</ol>
	{/if}
</div>

<style>
	.timeline {
		display: flex;
		flex-direction: column;
		gap: var(--space-4);
		min-width: 0;
	}
	.summary {
		display: grid;
		grid-template-columns: repeat(auto-fit, minmax(130px, 1fr));
		gap: var(--space-3);
		margin: 0;
		padding: var(--space-3) var(--space-4);
		background: var(--surface-2);
		border: 1px solid var(--line-faint);
		border-radius: var(--radius);
	}
	.summary div {
		min-width: 0;
	}
	dt {
		font-size: var(--text-xs);
		color: var(--text-3);
		margin-bottom: 2px;
	}
	dd {
		margin: 0;
		font-size: var(--text-sm);
		color: var(--text-1);
	}
	.error-box {
		display: flex;
		gap: var(--space-3);
		padding: var(--space-3);
		background: var(--danger-soft);
		border: 1px solid var(--danger-line);
		border-radius: var(--radius);
		color: var(--danger);
		min-width: 0;
	}
	.error-box > div {
		min-width: 0;
	}
	.error-box p {
		margin: 0;
	}
	.error-title {
		font-weight: var(--weight-medium);
		font-size: var(--text-sm);
	}
	.code {
		font-size: var(--text-xs);
		margin-top: 2px;
	}
	.msg {
		font-size: var(--text-sm);
		color: var(--text-1);
		margin-top: var(--space-1) !important;
		overflow-wrap: anywhere;
		white-space: pre-wrap;
	}
	.error-box.small {
		padding: var(--space-2) var(--space-3);
	}
	.note {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		margin: 0;
		font-size: var(--text-sm);
		color: var(--text-2);
	}
	.none {
		margin: 0;
	}
	.steps {
		list-style: none;
		margin: 0;
		padding: 0;
		display: flex;
		flex-direction: column;
	}
	.step {
		display: grid;
		grid-template-columns: 24px minmax(0, 1fr);
		gap: var(--space-3);
		position: relative;
		padding-bottom: var(--space-4);
	}
	.step:not(:last-child)::before {
		content: '';
		position: absolute;
		left: 11.5px;
		top: 28px;
		bottom: 4px;
		width: 1px;
		background: var(--line);
	}
	.step[data-status='failed'] .marker {
		outline: 2px solid var(--danger);
		outline-offset: 1px;
	}
	.step[data-status='skipped'] .marker {
		opacity: 0.45;
	}
	.step[data-status='running'] .marker {
		outline: 2px solid var(--info);
		outline-offset: 1px;
	}
	.marker {
		display: grid;
		place-items: center;
		align-self: start;
		width: 24px;
		height: 24px;
		border-radius: var(--radius-sm);
	}
	.body {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		min-width: 0;
	}
	.head {
		display: flex;
		align-items: center;
		flex-wrap: wrap;
		gap: var(--space-2);
		min-height: 24px;
	}
	.name {
		font-weight: var(--weight-medium);
		font-size: var(--text-sm);
		color: var(--text-1);
	}
	.id {
		font-size: var(--text-xs);
		color: var(--text-3);
	}
	.dur {
		font-size: var(--text-xs);
	}
	.small {
		font-size: var(--text-xs);
		margin: 0;
	}
	.console {
		margin: 0;
		padding: var(--space-3);
		background: var(--surface-2);
		border: 1px solid var(--line-faint);
		border-radius: var(--radius);
		font-family: var(--font-mono);
		font-size: var(--text-xs);
		color: var(--text-2);
		overflow-x: auto;
		white-space: pre-wrap;
		overflow-wrap: anywhere;
	}
	.prompt {
		color: var(--text-3);
	}
	.io {
		display: flex;
		gap: var(--space-4);
	}
	.toggle {
		display: inline-flex;
		align-items: center;
		gap: var(--space-1);
		padding: 2px var(--space-1) 2px 0;
		background: none;
		border: 0;
		border-radius: var(--radius-xs);
		font: inherit;
		font-size: var(--text-xs);
		color: var(--text-2);
		cursor: pointer;
	}
	.toggle:hover {
		color: var(--text-1);
	}
</style>

<script>
	import { onMount } from 'svelte';
	import { getLocale } from '#lib/paraglide/runtime.js';
	import { m } from '#lib/paraglide/messages.js';
	import { getRun } from '#lib/api/runs.js';
	import { getErrorMessage } from './error-message.js';
	import { formatDate, formatDuration, mergeRun } from './helpers.js';
	import RunStatus from './RunStatus.svelte';
	import RunTimeline from './RunTimeline.svelte';

	/**
	 * One run beside the list. It shows the list entry at once, then the run as it is now.
	 * Mount one panel per run: it reads the run once, when it opens.
	 * @type {{ run: any, onclose: () => void }}
	 */
	let { run, onclose } = $props();

	let detail = $state.raw(null);
	let error = $state('');
	let heading;

	const current = $derived(detail ? mergeRun(run, detail) : run);

	onMount(() => {
		heading.focus();
		const controller = new AbortController();
		getRun(run.areaId, run.id, controller.signal)
			.then((result) => {
				detail = result;
			})
			.catch((reason) => {
				if (controller.signal.aborted) return;
				console.error(`Unable to load run ${run.id}`, reason);
				error = getErrorMessage(reason);
			});
		return () => controller.abort();
	});
</script>

<svelte:window
	onkeydown={(event) => {
		if (event.key === 'Escape') onclose();
	}}
/>

<aside aria-labelledby="run-panel-title">
	<div class="panel-heading">
		<h2 id="run-panel-title" tabindex="-1" bind:this={heading}>{current.areaName}</h2>
		<button type="button" onclick={onclose}>{m.logs_close()}</button>
	</div>

	{#if error}
		<p class="error" role="alert">{error}</p>
	{/if}

	<dl>
		<div>
			<dt>{m.logs_column_status()}</dt>
			<dd><RunStatus status={current.status} /></dd>
		</div>
		<div>
			<dt>{m.logs_column_time()}</dt>
			<dd>
				{m.automations_run_started({ date: formatDate(current.createdAt, getLocale()) })}
			</dd>
		</div>
		{#if current.durationMs !== null}
			<div>
				<dt>{m.logs_column_duration()}</dt>
				<dd>{formatDuration(current.durationMs, getLocale())}</dd>
			</div>
		{/if}
		{#if current.status === 'waiting_retry' && current.nextAttemptAt}
			<div>
				<dt>{m.logs_next_attempt()}</dt>
				<dd>
					{m.automations_run_started({ date: formatDate(current.nextAttemptAt, getLocale()) })}
				</dd>
			</div>
		{/if}
		{#if current.branch}
			<div>
				<dt>{m.logs_column_branch()}</dt>
				<dd>
					{#if current.branch === 'then'}
						{m.builder_step_then()}
					{:else if current.branch === 'else'}
						{m.builder_step_else()}
					{:else}
						{current.branch}
					{/if}
				</dd>
			</div>
		{/if}
		{#if current.errorCode}
			<div>
				<dt>{m.logs_column_error()}</dt>
				<dd class="error"><code>{current.errorCode}</code></dd>
			</div>
		{/if}
	</dl>

	<h3>{m.automations_steps_heading()}</h3>
	<RunTimeline steps={current.steps} />
</aside>

<style>
	aside {
		min-width: 0;
		padding: 1.25rem;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	.panel-heading {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: 1rem;
	}

	h2,
	h3 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		line-height: 1.3;
	}

	h2 {
		font-size: 1.2rem;
		overflow-wrap: anywhere;
	}

	h3 {
		margin-bottom: 1rem;
		font-size: 1rem;
	}

	dl {
		display: grid;
		gap: 0.6rem;
		margin: 1.25rem 0;
	}

	dl div {
		display: flex;
		justify-content: space-between;
		gap: 1rem;
	}

	dt {
		color: #aab9b1;
	}

	dd {
		min-width: 0;
		margin: 0;
		text-align: right;
		overflow-wrap: anywhere;
	}

	code {
		font-family: var(--font-display);
		font-size: 0.85em;
	}

	button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	button:focus-visible,
	h2:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.error {
		color: #ff9a8b;
		line-height: 1.5;
	}
</style>

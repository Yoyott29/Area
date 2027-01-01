<script>
	import { getLocale } from '#lib/paraglide/runtime.js';
	import { m } from '#lib/paraglide/messages.js';
	import { errorSummary, formatDate, formatDuration } from './helpers.js';
	import RunStatus from './RunStatus.svelte';

	/** @type {{ run: any, selected: boolean, onopen: () => void }} One run of the Logs table. */
	let { run, selected, onopen } = $props();

	const date = $derived(formatDate(run.createdAt, getLocale()));
</script>

<tr class:selected>
	<td class="nowrap">
		<time datetime={run.createdAt}>{m.automations_run_started({ date })}</time>
	</td>
	<td class="name">
		<button
			id={`run-${run.id}`}
			type="button"
			aria-label={m.logs_open_action({ name: run.areaName, date })}
			aria-expanded={selected}
			onclick={onopen}
		>
			{run.areaName}
		</button>
	</td>
	<td class="nowrap"><RunStatus status={run.status} /></td>
	<td class="nowrap">
		{#if run.branch === 'then'}
			{m.builder_step_then()}
		{:else if run.branch === 'else'}
			{m.builder_step_else()}
		{:else}
			{run.branch ?? '—'}
		{/if}
	</td>
	<td class="nowrap">
		{run.durationMs === null ? '—' : formatDuration(run.durationMs, getLocale())}
	</td>
	<td class="run-error">{errorSummary(run)}</td>
</tr>

<style>
	td {
		padding: 0.75rem;
		border-top: 1px solid #29372f;
		text-align: left;
		vertical-align: top;
	}

	tr.selected td {
		background: #18211d;
	}

	.nowrap {
		white-space: nowrap;
	}

	.name {
		min-width: 10rem;
		overflow-wrap: anywhere;
	}

	button {
		padding: 0;
		border: 0;
		background: transparent;
		color: #ffb17e;
		font: inherit;
		font-weight: 700;
		text-align: left;
		cursor: pointer;
	}

	button:hover {
		text-decoration: underline;
	}

	button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.run-error {
		min-width: 8rem;
		color: #ff9a8b;
		font-family: var(--font-display);
		font-size: 0.85em;
		overflow-wrap: anywhere;
	}
</style>

<script>
	import { onMount } from 'svelte';
	import { getLocale } from '#lib/paraglide/runtime.js';
	import { m } from '#lib/paraglide/messages.js';
	import { getAccessToken } from '#lib/api/auth.js';
	import {
		deleteWorkflow,
		listWorkflowRuns,
		listWorkflows,
		replayWorkflowRun,
		updateWorkflowEnabled,
		WorkflowApiError
	} from '#lib/api/workflows.js';
	import { getDisplayedRunStatus } from '#lib/automations/run-status.js';
	import AppHeader from '#lib/components/AppHeader.svelte';

	let listState = $state('loading');
	let automations = $state([]);
	let listError = $state('');
	let signedIn = $state(false);
	let updateBusy = $state({});
	let updateErrors = $state({});
	let updateNotices = $state({});
	let deleteBusy = $state({});
	let deleteErrors = $state({});
	let deleteNotice = $state('');
	let expandedHistory = $state({});
	let historyByAutomation = $state({});
	let historyBusy = $state({});
	let historyErrors = $state({});
	let replayBusy = $state({});
	let replayErrors = $state({});
	let replayNotices = $state({});

	let listController;
	// Only aborted, never rendered, so it does not need to be reactive
	// eslint-disable-next-line svelte/prefer-svelte-reactivity
	const historyControllers = new Map();

	onMount(() => {
		signedIn = Boolean(getAccessToken());
		if (signedIn) {
			loadAutomations();
		} else {
			listState = 'auth_required';
		}

		return () => {
			listController?.abort();
			for (const controller of historyControllers.values()) controller.abort();
		};
	});

	async function loadAutomations() {
		if (!getAccessToken()) {
			signedIn = false;
			listState = 'auth_required';
			return;
		}

		listController?.abort();
		const controller = new AbortController();
		listController = controller;
		listState = 'loading';
		listError = '';

		try {
			automations = await listWorkflows(controller.signal);
			listState = automations.length ? 'ready' : 'empty';
		} catch (error) {
			if (controller.signal.aborted) return;
			console.error('Unable to load automations', error);
			listError = getErrorMessage(error);
			listState = error.status === 401 ? 'auth_required' : 'failed';
		}
	}

	function getErrorMessage(error) {
		if (error instanceof WorkflowApiError) {
			if (error.kind === 'configuration') return m.automations_api_configuration_error();
			if (error.kind === 'network') return m.automations_network_error();
			if (error.kind === 'invalid_response') return m.automations_invalid_response();
			if (error.status === 401) {
				signedIn = false;
				return m.automations_auth_required();
			}
			if (error.status === 404) return m.automations_not_found();
			if (error.kind === 'http') {
				return m.automations_server_error({ status: error.status });
			}
		}
		return m.automations_unexpected_error();
	}

	async function toggleEnabled(automation) {
		const { id } = automation;
		if (updateBusy[id] || deleteBusy[id] || !signedIn) return;

		updateBusy[id] = true;
		updateErrors[id] = '';
		updateNotices[id] = '';

		try {
			const updated = await updateWorkflowEnabled(id, !automation.enabled);
			automations = automations.map((item) =>
				item.id === id ? { ...item, enabled: updated.enabled } : item
			);
			updateNotices[id] = updated.enabled
				? m.automations_enabled_notice()
				: m.automations_paused_notice();
		} catch (error) {
			console.error(`Unable to update automation ${id}`, error);
			updateErrors[id] = getErrorMessage(error);
		} finally {
			updateBusy[id] = false;
		}
	}

	async function deleteAutomation(automation) {
		const { id, name } = automation;
		if (
			deleteBusy[id] ||
			updateBusy[id] ||
			!signedIn ||
			!window.confirm(m.automations_delete_confirm({ name }))
		) {
			return;
		}

		deleteBusy[id] = true;
		deleteErrors[id] = '';
		deleteNotice = '';

		try {
			await deleteWorkflow(id);
			historyControllers.get(id)?.abort();
			historyControllers.delete(id);
			automations = automations.filter((item) => item.id !== id);
			delete expandedHistory[id];
			delete historyByAutomation[id];
			delete historyBusy[id];
			delete historyErrors[id];
			delete updateErrors[id];
			delete updateNotices[id];
			listState = automations.length ? 'ready' : 'empty';
			deleteNotice = m.automations_deleted_notice();
		} catch (error) {
			console.error(`Unable to delete automation ${id}`, error);
			deleteErrors[id] = getErrorMessage(error);
		} finally {
			delete deleteBusy[id];
		}
	}

	function toggleHistory(automation) {
		const { id } = automation;
		expandedHistory[id] = !expandedHistory[id];
		if (
			expandedHistory[id] &&
			historyByAutomation[id] === undefined &&
			!historyBusy[id]
		) {
			loadHistory(automation);
		}
	}

	async function loadHistory(automation, refresh = false) {
		const { id } = automation;
		if (historyBusy[id] || (!refresh && historyByAutomation[id] !== undefined)) return;

		const controller = new AbortController();
		historyControllers.set(id, controller);
		historyBusy[id] = true;
		historyErrors[id] = '';

		try {
			historyByAutomation[id] = await listWorkflowRuns(id, controller.signal);
		} catch (error) {
			if (controller.signal.aborted) return;
			console.error(`Unable to load run history for automation ${id}`, error);
			historyErrors[id] = getErrorMessage(error);
		} finally {
			if (!controller.signal.aborted) {
				historyControllers.delete(id);
				historyBusy[id] = false;
			}
		}
	}

	async function replayRun(automation, run) {
		if (replayBusy[run.id] || !signedIn) return;

		replayBusy[run.id] = true;
		replayErrors[run.id] = '';
		replayNotices[automation.id] = '';

		try {
			await replayWorkflowRun(automation.id, run.id);
			replayNotices[automation.id] = m.automations_replayed_notice();
			await loadHistory(automation, true);
		} catch (error) {
			console.error(`Unable to replay run ${run.id}`, error);
			replayErrors[run.id] =
				error instanceof WorkflowApiError && error.status === 409
					? m.automations_replay_conflict()
					: getErrorMessage(error);
		} finally {
			delete replayBusy[run.id];
		}
	}

	function getRunStatusLabel(status) {
		switch (status.toLowerCase()) {
			case 'queued':
				return m.automations_run_queued();
			case 'running':
				return m.automations_run_running();
			case 'waiting_retry':
				return m.automations_run_waiting_retry();
			case 'succeeded':
				return m.automations_run_succeeded();
			case 'failed':
				return m.automations_run_failed();
			case 'dead_letter':
				return m.automations_run_dead_letter();
			case 'unknown':
				return m.automations_run_uncertain();
			default:
				return m.automations_run_unknown({ status });
		}
	}

	function formatDate(value) {
		return new Intl.DateTimeFormat(getLocale(), {
			dateStyle: 'medium',
			timeStyle: 'short',
			timeZone: 'UTC'
		}).format(new Date(value));
	}
</script>

<svelte:head>
	<title>{m.automations_title()} — AREA</title>
</svelte:head>

<AppHeader />

<main>
	<header class="page-heading">
		<p class="eyebrow">{m.automations_eyebrow()}</p>
		<h1>{m.automations_title()}</h1>
		<p class="intro">{m.automations_description()}</p>
	</header>

	{#if !signedIn && listState !== 'auth_required'}
		<p class="auth-notice" role="alert">
			{m.automations_auth_required()}
			<a href="/login">{m.automations_sign_in()}</a>
		</p>
	{/if}

	<section class="automation-section" aria-label={m.automations_list_label()}>
		<div class="section-heading">
			<h2>{m.automations_list_label()}</h2>
			{#if listState === 'ready' || listState === 'empty'}
				<button class="secondary-button" type="button" onclick={loadAutomations}>
					{m.automations_refresh()}
				</button>
			{/if}
		</div>

		{#if deleteNotice}
			<p class="success" role="status" aria-live="polite">{deleteNotice}</p>
		{/if}

		{#if listState === 'loading'}
			<p role="status" aria-live="polite">{m.automations_loading()}</p>
		{:else if listState === 'auth_required'}
			<p class="auth-notice" role="note">
				{m.automations_auth_required()}
				<a href="/login">{m.automations_sign_in()}</a>
			</p>
		{:else if listState === 'failed'}
			<p class="error" role="alert">{listError}</p>
			<button class="secondary-button" type="button" onclick={loadAutomations}>
				{m.automations_retry()}
			</button>
		{:else if listState === 'empty'}
			<p role="status">{m.automations_empty()}</p>
			<a class="primary-link" href="/builder">{m.automations_create()}</a>
		{:else}
			<div class="automation-list">
				{#each automations as automation (automation.id)}
					<article class="automation-card" aria-labelledby={`automation-title-${automation.id}`}>
						<div class="automation-heading">
							<div>
								<h3 id={`automation-title-${automation.id}`}>{automation.name}</h3>
								<p class="trigger-type">
									{m.automations_trigger({ trigger: automation.triggerType })}
								</p>
							</div>
							<span class="automation-status" class:paused={!automation.enabled}>
								{automation.enabled
									? m.automations_enabled()
									: m.automations_paused()}
							</span>
						</div>

						<div class="automation-actions">
							<a
								class="secondary-button"
								href={`/builder?edit=${encodeURIComponent(automation.id)}`}
								aria-label={m.automations_edit_action({ name: automation.name })}
							>
								{m.automations_edit()}
							</a>
							<button
								class="secondary-button"
								type="button"
								aria-label={automation.enabled
									? m.automations_pause_action({ name: automation.name })
									: m.automations_enable_action({ name: automation.name })}
								disabled={!signedIn || updateBusy[automation.id] || deleteBusy[automation.id]}
								aria-busy={Boolean(updateBusy[automation.id])}
								onclick={() => toggleEnabled(automation)}
							>
								{updateBusy[automation.id]
									? m.automations_updating()
									: automation.enabled
										? m.automations_pause()
										: m.automations_enable()}
							</button>
							<button
								class="secondary-button"
								type="button"
								aria-expanded={Boolean(expandedHistory[automation.id])}
								aria-controls={`run-history-${automation.id}`}
								aria-label={expandedHistory[automation.id]
									? m.automations_hide_history_action({ name: automation.name })
									: m.automations_show_history_action({ name: automation.name })}
								disabled={!signedIn || deleteBusy[automation.id]}
								onclick={() => toggleHistory(automation)}
							>
								{expandedHistory[automation.id]
									? m.automations_hide_history()
									: m.automations_show_history()}
							</button>
							<button
								class="danger-button"
								type="button"
								aria-label={m.automations_delete_action({ name: automation.name })}
								disabled={!signedIn || deleteBusy[automation.id] || updateBusy[automation.id]}
								aria-busy={Boolean(deleteBusy[automation.id])}
								onclick={() => deleteAutomation(automation)}
							>
								{deleteBusy[automation.id]
									? m.automations_deleting()
									: m.automations_delete()}
							</button>
						</div>

						{#if deleteErrors[automation.id]}
							<p class="error" role="alert">{deleteErrors[automation.id]}</p>
						{/if}
						{#if updateErrors[automation.id]}
							<p class="error" role="alert">{updateErrors[automation.id]}</p>
						{/if}
						{#if updateNotices[automation.id]}
							<p class="success" role="status" aria-live="polite">
								{updateNotices[automation.id]}
							</p>
						{/if}

						<section
							id={`run-history-${automation.id}`}
							class="run-history"
							aria-label={m.automations_history_label({ name: automation.name })}
							hidden={!expandedHistory[automation.id]}
						>
							<div class="history-heading">
								<h4>{m.automations_show_history_heading()}</h4>
								{#if historyByAutomation[automation.id] !== undefined}
									<button
										class="text-button"
										type="button"
										disabled={historyBusy[automation.id]}
										onclick={() => loadHistory(automation, true)}
									>
										{m.automations_refresh_history()}
									</button>
								{/if}
							</div>

							{#if replayNotices[automation.id]}
								<p class="success" role="status" aria-live="polite">
									{replayNotices[automation.id]}
								</p>
							{/if}

							{#if historyBusy[automation.id]}
								<p role="status" aria-live="polite">{m.automations_history_loading()}</p>
							{:else if historyErrors[automation.id]}
								<p class="error" role="alert">{historyErrors[automation.id]}</p>
								<button
									class="text-button"
									type="button"
									onclick={() => loadHistory(automation, true)}
								>
									{m.automations_retry()}
								</button>
							{:else if historyByAutomation[automation.id]?.length === 0}
								<p role="status">{m.automations_history_empty()}</p>
							{:else if historyByAutomation[automation.id]}
								<ol class="run-list">
									{#each historyByAutomation[automation.id] as run (run.id)}
										{@const displayedStatus = getDisplayedRunStatus(run)}
										<li class="run-card">
											<div class="run-heading">
												<span
													class="run-status"
													class:failed={displayedStatus === 'failed' ||
														displayedStatus === 'dead_letter'}
													class:successful={displayedStatus === 'succeeded'}
												>
													{getRunStatusLabel(displayedStatus)}
												</span>
												<time datetime={run.createdAt}>
													{m.automations_run_started({
														date: formatDate(run.createdAt)
													})}
												</time>
											</div>
											<p class="event-key">
												{m.automations_event_label()}
												<code>{run.eventKey}</code>
											</p>
											{#if displayedStatus === 'dead_letter'}
												<div class="dead-letter">
													{#if run.errorCode}
														<p class="step-error">
															{m.automations_dead_letter_reason({ code: run.errorCode })}
														</p>
													{/if}
													<button
														class="secondary-button"
														type="button"
														aria-label={m.automations_replay_action({
															date: formatDate(run.createdAt)
														})}
														disabled={!signedIn ||
															replayBusy[run.id] ||
															historyBusy[automation.id] ||
															deleteBusy[automation.id]}
														aria-busy={Boolean(replayBusy[run.id])}
														onclick={() => replayRun(automation, run)}
													>
														{replayBusy[run.id]
															? m.automations_replaying()
															: m.automations_replay()}
													</button>
													{#if replayErrors[run.id]}
														<p class="error" role="alert">{replayErrors[run.id]}</p>
													{/if}
												</div>
											{/if}
											{#if run.steps.length}
												<h5>{m.automations_steps_heading()}</h5>
												<ul class="step-list">
													{#each run.steps as step (`${run.id}-${step.nodeId}`)}
														<li class:failed={step.status.toLowerCase() === 'failed'}>
															<div class="step-heading">
																<strong>{step.nodeType}</strong>
																<span>{getRunStatusLabel(step.status)}</span>
															</div>
															<code>{step.nodeId}</code>
															{#if step.attempts > 1}
																<p class="muted">
																	{m.automations_attempts({ count: step.attempts })}
																</p>
															{/if}
															{#if step.errorCode || step.errorMessage}
																<p class="step-error">
																	{#if step.errorCode}
																		<strong>{m.automations_error_code({ code: step.errorCode })}</strong>
																	{/if}
																	{#if step.errorMessage}
																		{step.errorMessage}
																	{/if}
																</p>
															{/if}
														</li>
													{/each}
												</ul>
											{:else}
												<p class="muted">{m.automations_no_steps()}</p>
											{/if}
										</li>
									{/each}
								</ol>
							{/if}
						</section>
					</article>
				{/each}
			</div>
		{/if}
	</section>
</main>

<style>
	main {
		width: min(100% - 2rem, 72rem);
		margin-inline: auto;
		padding-block: clamp(2.5rem, 8vw, 5rem);
	}

	.page-heading {
		max-width: 48rem;
		margin-bottom: 2rem;
	}

	.eyebrow {
		margin: 0 0 0.75rem;
		color: #ff8a3d;
		font-family: var(--font-display);
		font-size: 0.8rem;
		letter-spacing: 0.16em;
		text-transform: uppercase;
	}

	h1,
	h2,
	h3,
	h4,
	h5 {
		margin: 0;
		color: #f3f7f5;
		font-family: var(--font-display);
		line-height: 1.3;
	}

	h1 {
		font-size: clamp(2rem, 6vw, 3.5rem);
	}

	h2 {
		font-size: 1.4rem;
	}

	h3 {
		font-size: 1.2rem;
		overflow-wrap: anywhere;
	}

	h4 {
		font-size: 1rem;
	}

	h5 {
		margin-top: 1rem;
		font-size: 0.9rem;
	}

	.intro {
		max-width: 60ch;
		margin: 1rem 0 0;
		color: #aab9b1;
		line-height: 1.7;
	}

	.auth-notice {
		margin: 0 0 1rem;
		padding: 0.9rem 1rem;
		border-left: 3px solid #ffb17e;
		background: #18211d;
		color: #d8e4de;
		line-height: 1.6;
	}

	.auth-notice a,
	.primary-link {
		color: #ffb17e;
		font-weight: 700;
	}

	.auth-notice a {
		margin-left: 0.4rem;
	}

	.automation-section {
		margin-top: 2rem;
	}

	.section-heading,
	.automation-heading,
	.history-heading,
	.run-heading,
	.step-heading {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: 1rem;
	}

	.section-heading {
		align-items: center;
		margin-bottom: 1rem;
	}

	.automation-list {
		display: grid;
		gap: 1rem;
	}

	.automation-card {
		display: grid;
		gap: 1rem;
		min-width: 0;
		padding: 1.25rem;
		border: 1px solid #29372f;
		border-radius: 0.75rem;
		background: #101914;
	}

	.automation-heading {
		align-items: center;
	}

	.trigger-type,
	.muted {
		margin: 0.4rem 0 0;
		color: #aab9b1;
		font-size: 0.9rem;
		overflow-wrap: anywhere;
	}

	.automation-status {
		flex: 0 0 auto;
		padding: 0.3rem 0.6rem;
		border: 1px solid #4d9b69;
		border-radius: 999px;
		color: #b6eac5;
		font-size: 0.8rem;
	}

	.automation-status.paused {
		border-color: #68766f;
		color: #d8e4de;
	}

	.automation-actions {
		display: flex;
		flex-wrap: wrap;
		gap: 0.75rem;
	}

	.primary-link,
	.secondary-button,
	.danger-button,
	.text-button {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border-radius: 0.5rem;
		font: inherit;
		font-weight: 700;
	}

	.primary-link {
		width: fit-content;
		border: 1px solid #ff8a3d;
		background: #ff8a3d;
		color: #0d1210;
		text-decoration: none;
	}

	.secondary-button,
	.text-button {
		border: 1px solid #53675e;
		background: #18211d;
		color: #d8e4de;
		cursor: pointer;
	}

	.danger-button {
		border: 1px solid #a95046;
		background: #2b1715;
		color: #ffb1a7;
		cursor: pointer;
	}

	.text-button {
		min-height: auto;
		padding: 0.35rem 0.5rem;
		color: #ffb17e;
	}

	button:disabled {
		cursor: not-allowed;
		opacity: 0.6;
	}

	button:focus-visible,
	a:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}

	.error,
	.success {
		margin: 0;
		line-height: 1.5;
		overflow-wrap: anywhere;
	}

	.error,
	.step-error {
		color: #ff9a8b;
	}

	.success {
		color: #9de0b5;
	}

	.run-history {
		padding-top: 1rem;
		border-top: 1px solid #29372f;
	}

	.history-heading {
		align-items: center;
		margin-bottom: 0.75rem;
	}

	.run-list,
	.step-list {
		display: grid;
		gap: 0.75rem;
		margin: 0;
		padding: 0;
		list-style: none;
	}

	.run-card {
		padding: 1rem;
		border: 1px solid #35443c;
		border-radius: 0.5rem;
		background: #141d18;
	}

	.run-heading {
		align-items: center;
		color: #aab9b1;
		font-size: 0.9rem;
	}

	.run-status {
		font-weight: 700;
		color: #e7d59b;
	}

	.run-status.failed,
	.step-list li.failed .step-heading span {
		color: #ff9a8b;
	}

	.run-status.successful {
		color: #9de0b5;
	}

	.event-key {
		margin: 0.75rem 0;
		overflow-wrap: anywhere;
	}

	code {
		font-family: var(--font-display);
		font-size: 0.85em;
		overflow-wrap: anywhere;
	}

	.step-list li {
		padding: 0.75rem;
		border-left: 2px solid #53675e;
		background: #101914;
	}

	.step-list li.failed {
		border-left-color: #ff9a8b;
	}

	.step-heading {
		align-items: center;
		margin-bottom: 0.25rem;
	}

	.step-error {
		margin: 0.5rem 0 0;
		overflow-wrap: anywhere;
	}

	.dead-letter {
		display: grid;
		justify-items: start;
		gap: 0.75rem;
		margin-bottom: 0.75rem;
	}

	.dead-letter .step-error {
		margin: 0;
	}

	@media (max-width: 36rem) {
		.section-heading {
			align-items: flex-start;
			flex-direction: column;
			gap: 0.75rem;
		}

		.automation-heading,
		.run-heading {
			align-items: flex-start;
			flex-direction: column;
			gap: 0.5rem;
		}
	}
</style>

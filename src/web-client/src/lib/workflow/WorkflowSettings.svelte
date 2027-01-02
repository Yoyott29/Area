<script>
	import { m } from '#lib/paraglide/messages.js';
	import { getWorkflow, patchWorkflowSettings } from '#lib/api/workflows.js';
	import {
		copyText,
		readHookUrl,
		readSettings,
		rememberAttempts,
		retryChange,
		saveSettings
	} from '#lib/api/workflow-settings.js';

	/** The area as GET /areas/{id} returned it. The parent re-creates this component per area. */
	let { area } = $props();

	// svelte-ignore state_referenced_locally
	let settings = $state(readSettings(area));
	// svelte-ignore state_referenced_locally
	let attempts = $state(rememberAttempts(settings?.retryMaxAttempts));
	let saving = $state(false);
	let status = $state('');
	let hookInput = $state();

	const hookUrl = $derived(readHookUrl(area));

	async function save(input, change) {
		saving = true;
		status = m.wf_settings_saving();
		try {
			settings = await saveSettings(area.id, change, {
				patch: patchWorkflowSettings,
				load: getWorkflow
			});
			attempts = rememberAttempts(settings.retryMaxAttempts, attempts);
			status = m.wf_settings_saved();
		} catch (error) {
			console.error(`Unable to save settings of automation ${area.id}`, error);
			// Back to the last value the server confirmed.
			input.checked =
				'notifyOnFailure' in change ? settings.notifyOnFailure : settings.retryMaxAttempts > 1;
			status = error.status === 401 ? m.automations_auth_required() : m.wf_settings_save_failed();
		} finally {
			saving = false;
		}
	}

	// The switches stay focusable while a save runs; further clicks are ignored.
	function holdWhileSaving(event) {
		if (saving) event.preventDefault();
	}

	async function copy() {
		status = '';
		const result = await copyText(hookUrl, navigator.clipboard, () => {
			hookInput.focus();
			hookInput.select();
		});
		status = result === 'copied' ? m.wf_settings_copied() : m.wf_settings_copy_manual();
	}
</script>

<section class="settings" aria-labelledby="settings-title">
	<h2 id="settings-title">{m.wf_settings_title()}</h2>

	{#if settings}
		<div class="setting">
			<input
				id="setting-retry"
				type="checkbox"
				role="switch"
				checked={settings.retryMaxAttempts > 1}
				aria-describedby={settings.retryMaxAttempts === null
					? 'setting-retry-hint setting-retry-inherited'
					: 'setting-retry-hint'}
				aria-disabled={saving}
				onclick={holdWhileSaving}
				onchange={(event) =>
					save(event.currentTarget, retryChange(event.currentTarget.checked, attempts))}
			/>
			<label for="setting-retry">{m.wf_settings_retry_label()}</label>
			<p id="setting-retry-hint">{m.wf_settings_retry_hint({ count: attempts })}</p>
			{#if settings.retryMaxAttempts === null}
				<p id="setting-retry-inherited">{m.wf_settings_retry_inherited()}</p>
			{/if}
		</div>

		<div class="setting">
			<input
				id="setting-notify"
				type="checkbox"
				role="switch"
				checked={settings.notifyOnFailure}
				aria-describedby="setting-notify-hint"
				aria-disabled={saving}
				onclick={holdWhileSaving}
				onchange={(event) =>
					save(event.currentTarget, { notifyOnFailure: event.currentTarget.checked })}
			/>
			<label for="setting-notify">{m.wf_settings_notify_label()}</label>
			<p id="setting-notify-hint">{m.wf_settings_notify_hint()}</p>
		</div>
	{:else}
		<p role="note">{m.wf_settings_unavailable()}</p>
	{/if}

	{#if hookUrl}
		<div class="hook">
			<label for="setting-hook">{m.wf_settings_hook_label()}</label>
			<div class="hook-row">
				<input
					id="setting-hook"
					type="text"
					readonly
					value={hookUrl}
					bind:this={hookInput}
					aria-describedby="setting-hook-hint"
				/>
				<button type="button" aria-label={m.wf_settings_copy_action()} onclick={copy}>
					{m.wf_settings_copy()}
				</button>
			</div>
			<p id="setting-hook-hint">
				{area.enabled ? m.wf_settings_hook_hint() : m.wf_settings_hook_paused()}
			</p>
		</div>
	{/if}

	<p role="status" aria-live="polite">{status}</p>
</section>

<style>
	.settings {
		display: grid;
		gap: 1.25rem;
		color: #d8e4de;
	}

	.setting {
		display: grid;
		grid-template-columns: auto 1fr;
		align-items: center;
		column-gap: 0.75rem;
	}

	.setting p {
		grid-column: 2;
	}

	p {
		margin: 0.35rem 0 0;
		color: #aab9b1;
		line-height: 1.5;
	}

	.hook-row {
		display: flex;
		flex-wrap: wrap;
		gap: 0.75rem;
		margin-top: 0.35rem;
	}

	.hook-row input {
		flex: 1 1 16rem;
		min-width: 0;
		padding: 0.65rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #101914;
		color: inherit;
		font: inherit;
	}

	input[type='checkbox'] {
		width: 1.25rem;
		height: 1.25rem;
		accent-color: #ff8a3d;
	}

	button {
		min-height: 2.75rem;
		padding: 0.65rem 1rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: inherit;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	input:focus-visible,
	button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}
</style>

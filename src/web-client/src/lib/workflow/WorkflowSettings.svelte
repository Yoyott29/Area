<script>
	import { m } from '#lib/paraglide/messages.js';
	import { Switch } from '#lib/ui';

	/** @type {{ settings: { retryOnFailure?: boolean, notifyOnFailure?: boolean } }} */
	let { settings = $bindable({}) } = $props();
</script>

<div class="settings">
	<Switch bind:checked={settings.retryOnFailure} label={m.wf_setting_retry()} description={m.wf_setting_retry_hint()} />
	<Switch bind:checked={settings.notifyOnFailure} label={m.wf_setting_notify()} description={m.wf_setting_notify_hint()} />
</div>

<style>
	.settings {
		display: flex;
		flex-direction: column;
		gap: var(--space-3);
	}
</style>

<script>
	import { m } from '#lib/paraglide/messages.js';

	/** @type {{ status: string }} The status of a run or of a step. */
	let { status } = $props();

	function getLabel(value) {
		switch (value) {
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
				return m.automations_run_unknown({ status: value });
		}
	}
</script>

<span
	class="run-status"
	class:failed={status === 'failed' || status === 'dead_letter'}
	class:successful={status === 'succeeded'}
>
	{getLabel(status)}
</span>

<style>
	.run-status {
		color: #e7d59b;
		font-weight: 700;
	}

	.run-status.failed {
		color: #ff9a8b;
	}

	.run-status.successful {
		color: #9de0b5;
	}
</style>

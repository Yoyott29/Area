<script>
	import { m } from '#lib/paraglide/messages.js';
	import Badge from './Badge.svelte';

	/**
	 * @type {{ status: string, label?: string, size?: 'sm'|'md', class?: any }}
	 * Run statuses: queued, running, waiting_retry, succeeded, failed, dead_letter.
	 * Step statuses add: skipped, unknown. Workflow: enabled, paused. Connection: active, needs_reconnect.
	 */
	let { status, label, size = 'md', class: className } = $props();

	const STATUSES = {
		queued: { tone: 'neutral', dot: true, hollow: true, text: () => m.common_status_queued() },
		running: { tone: 'info', dot: true, pulse: true, text: () => m.common_status_running() },
		waiting_retry: { tone: 'warning', icon: 'retry', text: () => m.common_status_waiting_retry() },
		succeeded: { tone: 'success', icon: 'check', text: () => m.common_status_succeeded() },
		failed: { tone: 'danger', icon: 'x', text: () => m.common_status_failed() },
		dead_letter: { tone: 'danger', icon: 'alert-triangle', variant: 'outline', text: () => m.common_status_dead_letter() },
		skipped: { tone: 'neutral', icon: 'minus', text: () => m.common_status_skipped() },
		unknown: { tone: 'warning', icon: 'help-circle', text: () => m.common_status_unknown() },
		enabled: { tone: 'success', dot: true, text: () => m.common_status_enabled() },
		paused: { tone: 'neutral', dot: true, hollow: true, text: () => m.common_status_paused() },
		active: { tone: 'success', dot: true, text: () => m.common_status_active() },
		needs_reconnect: { tone: 'warning', dot: true, hollow: true, text: () => m.common_status_needs_reconnect() }
	};

	const config = $derived(STATUSES[status?.toLowerCase?.()] ?? STATUSES.unknown);
</script>

<Badge
	tone={config.tone}
	variant={config.variant ?? 'soft'}
	icon={config.icon}
	dot={config.dot}
	pulse={config.pulse}
	hollow={config.hollow}
	{size}
	class={className}
	data-status={status}
>
	{label ?? config.text()}
</Badge>

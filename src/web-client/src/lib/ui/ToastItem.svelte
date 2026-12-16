<script>
	import { m } from '#lib/paraglide/messages.js';
	import { toasts } from '#lib/state/toasts.svelte.js';
	import Icon from './Icon.svelte';

	/** @type {{ toast: { id: number, tone: string, title: string, description?: string, action?: { label: string, onclick: () => void }, duration: number } }} */
	let { toast } = $props();

	const ICONS = { success: 'check-circle', error: 'alert-circle', info: 'info' };
	let paused = $state(false);

	$effect(() => {
		if (paused || !toast.duration) return;
		const timer = setTimeout(() => toasts.dismiss(toast.id), toast.duration);
		return () => clearTimeout(timer);
	});
</script>

<li
	class={['toast', toast.tone]}
	onpointerenter={() => (paused = true)}
	onpointerleave={() => (paused = false)}
	onfocusin={() => (paused = true)}
	onfocusout={() => (paused = false)}
>
	<Icon name={ICONS[toast.tone]} size={16} class="toast-icon" />
	<div class="text">
		<p class="title">{toast.title}</p>
		{#if toast.description}<p class="description">{toast.description}</p>{/if}
	</div>
	{#if toast.action}
		<button
			type="button"
			class="action"
			onclick={() => {
				toast.action.onclick();
				toasts.dismiss(toast.id);
			}}>{toast.action.label}</button
		>
	{/if}
	<button type="button" class="dismiss" aria-label={m.common_dismiss()} onclick={() => toasts.dismiss(toast.id)}>
		<Icon name="x" size={14} />
	</button>
</li>

<style>
	.toast {
		--tone: var(--info);
		display: flex;
		align-items: flex-start;
		gap: var(--space-3);
		width: 100%;
		padding: var(--space-3) var(--space-3) var(--space-3) var(--space-4);
		border-radius: var(--radius-lg);
		background: var(--surface-2);
		box-shadow: var(--shadow-lg);
		pointer-events: auto;
		animation: toast-in var(--dur-3) var(--ease-out);
	}

	.success {
		--tone: var(--success);
	}

	.error {
		--tone: var(--danger);
	}

	@keyframes toast-in {
		from {
			opacity: 0;
			transform: translateY(8px);
		}
	}

	.toast :global(.toast-icon) {
		margin-top: 2px;
		color: var(--tone);
	}

	.text {
		flex: 1;
		min-width: 0;
		display: flex;
		flex-direction: column;
		gap: 2px;
	}

	.title {
		color: var(--text-1);
		font-size: var(--text-md);
		font-weight: var(--weight-medium);
	}

	.description {
		color: var(--text-2);
		font-size: var(--text-sm);
	}

	.action {
		flex: none;
		height: 26px;
		padding: 0 var(--space-2);
		border-radius: var(--radius-sm);
		border: 1px solid var(--line-strong);
		color: var(--text-1);
		font-size: var(--text-sm);
		font-weight: var(--weight-medium);
	}

	.action:hover {
		background: var(--surface-3);
	}

	.dismiss {
		flex: none;
		display: inline-flex;
		padding: 4px;
		border-radius: var(--radius-xs);
		color: var(--text-3);
	}

	.dismiss:hover {
		color: var(--text-1);
		background: var(--surface-3);
	}
</style>

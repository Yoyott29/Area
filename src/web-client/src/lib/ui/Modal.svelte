<script>
	import { m } from '#lib/paraglide/messages.js';
	import IconButton from './IconButton.svelte';

	/**
	 * @type {{
	 *   open?: boolean, title: string, description?: string, size?: 'sm'|'md'|'lg'|'xl',
	 *   closeOnBackdrop?: boolean, onclose?: () => void,
	 *   children?: import('svelte').Snippet, footer?: import('svelte').Snippet, class?: any
	 * }}
	 * Native <dialog> opened with showModal(): focus is trapped by the browser (rest of the page is inert),
	 * Escape closes, focus returns to the opener. Content is mounted only while open.
	 */
	let {
		open = $bindable(false),
		title,
		description,
		size = 'md',
		closeOnBackdrop = true,
		onclose,
		children,
		footer,
		class: className
	} = $props();

	const uid = $props.id();
	let dialog = $state();

	$effect(() => {
		if (!dialog) return;
		if (open && !dialog.open) dialog.showModal();
		else if (!open && dialog.open) dialog.close();
	});

	function handleClose() {
		if (open) open = false;
		onclose?.();
	}

	function handleClick(event) {
		if (closeOnBackdrop && event.target === dialog) open = false;
	}
</script>

<!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
<dialog
	bind:this={dialog}
	class={['modal', size, className]}
	aria-labelledby="modal-{uid}-title"
	aria-describedby={description ? `modal-${uid}-desc` : undefined}
	onclose={handleClose}
	onclick={handleClick}
>
	{#if open}
		<div class="panel">
			<header class="head">
				<div class="titles">
					<h2 id="modal-{uid}-title">{title}</h2>
					{#if description}<p id="modal-{uid}-desc">{description}</p>{/if}
				</div>
				<IconButton icon="x" label={m.common_close()} size="sm" tooltip={false} onclick={() => (open = false)} />
			</header>
			<div class="body">{@render children?.()}</div>
			{#if footer}<footer class="foot">{@render footer()}</footer>{/if}
		</div>
	{/if}
</dialog>

<style>
	.modal {
		width: min(100% - 32px, var(--modal-width));
		max-height: min(100dvh - 64px, 880px);
		margin: auto;
		padding: 0;
		border: 1px solid var(--line-strong);
		border-radius: var(--radius-xl);
		background: var(--surface-1);
		color: var(--text-1);
		box-shadow: var(--shadow-lg);
		overflow: hidden;
	}

	.sm {
		--modal-width: 400px;
	}

	.md {
		--modal-width: 520px;
	}

	.lg {
		--modal-width: 720px;
	}

	.xl {
		--modal-width: 960px;
	}

	.modal[open] {
		animation: modal-in var(--dur-3) var(--ease-out);
	}

	.modal[open]::backdrop {
		animation: fade-in var(--dur-3) var(--ease-out);
	}

	@keyframes modal-in {
		from {
			opacity: 0;
			transform: translateY(8px);
		}
	}

	@keyframes fade-in {
		from {
			opacity: 0;
		}
	}

	.panel {
		display: flex;
		flex-direction: column;
		max-height: inherit;
	}

	.head {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: var(--space-4);
		padding: var(--space-5) var(--space-5) var(--space-3) var(--space-6);
	}

	.titles {
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
		padding-top: 2px;
	}

	h2 {
		font-size: var(--text-xl);
		font-weight: var(--weight-semibold);
	}

	.titles p {
		color: var(--text-2);
		font-size: var(--text-sm);
	}

	.body {
		padding: var(--space-2) var(--space-6) var(--space-6);
		overflow: auto;
	}

	.foot {
		display: flex;
		justify-content: flex-end;
		gap: var(--space-2);
		padding: var(--space-4) var(--space-6);
		border-top: 1px solid var(--line);
		background: var(--surface-2);
	}
</style>

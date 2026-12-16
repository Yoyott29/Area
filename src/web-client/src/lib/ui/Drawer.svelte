<script>
	import { m } from '#lib/paraglide/messages.js';
	import IconButton from './IconButton.svelte';

	/**
	 * @type {{
	 *   open?: boolean, title: string, description?: string, side?: 'right'|'left', width?: string,
	 *   hideHeader?: boolean, onclose?: () => void,
	 *   children?: import('svelte').Snippet, footer?: import('svelte').Snippet, class?: any
	 * }}
	 * Side panel on a native modal <dialog> (focus trap, Escape, focus restore). Content mounts while open.
	 */
	let {
		open = $bindable(false),
		title,
		description,
		side = 'right',
		width = '440px',
		hideHeader = false,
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
</script>

<!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_noninteractive_element_interactions -->
<dialog
	bind:this={dialog}
	class={['drawer', side, className]}
	style:--drawer-width={width}
	aria-labelledby="drawer-{uid}-title"
	onclose={handleClose}
	onclick={(event) => event.target === dialog && (open = false)}
>
	{#if open}
		<div class="panel">
			<header class={['head', { 'sr-only': hideHeader }]}>
				<div class="titles">
					<h2 id="drawer-{uid}-title">{title}</h2>
					{#if description}<p>{description}</p>{/if}
				</div>
				<IconButton icon="x" label={m.common_close()} size="sm" tooltip={false} onclick={() => (open = false)} />
			</header>
			<div class="body">{@render children?.()}</div>
			{#if footer}<footer class="foot">{@render footer()}</footer>{/if}
		</div>
	{/if}
</dialog>

<style>
	.drawer {
		position: fixed;
		inset: 0 0 0 auto;
		width: min(100vw, var(--drawer-width));
		max-width: 100vw;
		height: 100dvh;
		max-height: 100dvh;
		margin: 0;
		padding: 0;
		border: 0;
		border-left: 1px solid var(--line-strong);
		background: var(--surface-1);
		color: var(--text-1);
		box-shadow: var(--shadow-lg);
	}

	.drawer.left {
		inset: 0 auto 0 0;
		border-left: 0;
		border-right: 1px solid var(--line-strong);
	}

	.drawer[open] {
		animation: slide-in-right var(--dur-3) var(--ease-out);
	}

	.drawer.left[open] {
		animation-name: slide-in-left;
	}

	.drawer[open]::backdrop {
		animation: fade-in var(--dur-3) var(--ease-out);
	}

	@keyframes slide-in-right {
		from {
			transform: translateX(24px);
			opacity: 0;
		}
	}

	@keyframes slide-in-left {
		from {
			transform: translateX(-24px);
			opacity: 0;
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
		height: 100%;
	}

	.head {
		display: flex;
		align-items: flex-start;
		justify-content: space-between;
		gap: var(--space-4);
		padding: var(--space-4) var(--space-4) var(--space-4) var(--space-5);
		border-bottom: 1px solid var(--line);
	}

	.titles {
		display: flex;
		flex-direction: column;
		gap: 2px;
		padding-top: 4px;
	}

	h2 {
		font-size: var(--text-lg);
		font-weight: var(--weight-semibold);
	}

	.titles p {
		color: var(--text-2);
		font-size: var(--text-sm);
	}

	.body {
		flex: 1;
		min-height: 0;
		overflow: auto;
		padding: var(--space-5);
	}

	.foot {
		display: flex;
		justify-content: flex-end;
		gap: var(--space-2);
		padding: var(--space-3) var(--space-5);
		border-top: 1px solid var(--line);
		background: var(--surface-2);
	}
</style>

<script>
	import { m } from '#lib/paraglide/messages.js';
	import { toasts } from '#lib/state/toasts.svelte.js';
	import ToastItem from './ToastItem.svelte';

	// Mounted once in the root layout. Screen readers get the latest message through two
	// live regions that exist from the start (errors are assertive, the rest polite).
	const latestPolite = $derived(toasts.items.findLast((item) => item.tone !== 'error'));
	const latestAlert = $derived(toasts.items.findLast((item) => item.tone === 'error'));
</script>

<section class="toaster" aria-label={m.common_notifications()}>
	<ol>
		{#each toasts.items as toast (toast.id)}
			<ToastItem {toast} />
		{/each}
	</ol>
</section>

<div class="sr-only" aria-live="polite" aria-atomic="true">
	{#if latestPolite}{latestPolite.title}{latestPolite.description ? `. ${latestPolite.description}` : ''}{/if}
</div>
<div class="sr-only" aria-live="assertive" aria-atomic="true">
	{#if latestAlert}{latestAlert.title}{latestAlert.description ? `. ${latestAlert.description}` : ''}{/if}
</div>

<style>
	.toaster {
		position: fixed;
		z-index: var(--z-toast);
		right: var(--space-4);
		bottom: var(--space-4);
		width: min(380px, calc(100vw - 32px));
		pointer-events: none;
	}

	ol {
		display: flex;
		flex-direction: column;
		gap: var(--space-2);
		margin: 0;
		padding: 0;
		list-style: none;
	}
</style>

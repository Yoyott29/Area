<script>
	import { m } from '#lib/paraglide/messages.js';
	import { errorMessage } from '#lib/api/client.js';
	import Button from './Button.svelte';
	import EmptyState from './EmptyState.svelte';

	/**
	 * @type {{ error: any, title?: string, onretry?: () => void, retrying?: boolean, size?: 'sm'|'md',
	 *   action?: import('svelte').Snippet, class?: any }}
	 * The standard "could not load" state for any ApiError: localized message + retry button.
	 */
	let { error, title, onretry, retrying = false, size = 'md', action: extraAction, class: className } = $props();
</script>

<EmptyState
	tone="danger"
	icon="plug"
	{size}
	title={title ?? m.common_error_title()}
	description={errorMessage(error)}
	class={className}
>
	{#snippet action()}
		{#if onretry}
			<Button icon="retry" loading={retrying} onclick={onretry}>{m.common_retry()}</Button>
		{/if}
		{@render extraAction?.()}
	{/snippet}
</EmptyState>

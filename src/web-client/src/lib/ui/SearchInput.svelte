<script>
	import { m } from '#lib/paraglide/messages.js';
	import Icon from './Icon.svelte';
	import Kbd from './Kbd.svelte';

	/**
	 * @type {{ value?: string, label?: string, placeholder?: string, size?: 'sm'|'md', shortcut?: string,
	 *   element?: HTMLInputElement, class?: any, [key: string]: any }}
	 * `shortcut` (e.g. "/") focuses the field from anywhere on the page.
	 */
	let {
		value = $bindable(''),
		label = m.common_search(),
		placeholder = m.common_search_placeholder(),
		size = 'md',
		shortcut,
		element = $bindable(),
		class: className,
		...rest
	} = $props();

	function onWindowKeydown(event) {
		if (!shortcut || event.key !== shortcut || event.metaKey || event.ctrlKey || event.altKey) return;
		const target = /** @type {HTMLElement} */ (event.target);
		if (target.closest('input, textarea, select, [contenteditable="true"]')) return;
		event.preventDefault();
		element?.focus();
	}

	function onKeydown(event) {
		if (event.key === 'Escape' && value) {
			event.stopPropagation();
			value = '';
		}
	}
</script>

<svelte:window onkeydown={onWindowKeydown} />

<div class={['ui-control', 'search', size, className]} role="search">
	<Icon name="search" size={size === 'sm' ? 14 : 16} class="search-icon" />
	<input bind:this={element} bind:value type="search" aria-label={label} {placeholder} onkeydown={onKeydown} {...rest} />
	{#if value}
		<button type="button" class="clear" aria-label={m.common_clear_search()} onclick={() => ((value = ''), element?.focus())}>
			<Icon name="x" size={14} />
		</button>
	{:else if shortcut}
		<Kbd>{shortcut}</Kbd>
	{/if}
</div>

<style>
	.search {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		height: var(--control-md);
		padding: 0 var(--space-2) 0 var(--space-3);
	}

	.sm {
		height: var(--control-sm);
		font-size: var(--text-sm);
		border-radius: var(--radius-sm);
	}

	input {
		flex: 1;
		min-width: 0;
		height: 100%;
		border: 0;
		outline: none;
		background: transparent;
	}

	input::-webkit-search-cancel-button {
		display: none;
	}

	.search :global(.search-icon) {
		color: var(--text-3);
	}

	.clear {
		display: inline-flex;
		padding: 3px;
		border-radius: var(--radius-xs);
		color: var(--text-3);
	}

	.clear:hover {
		color: var(--text-1);
		background: var(--surface-3);
	}
</style>

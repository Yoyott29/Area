<script>
	import { tick } from 'svelte';
	import Icon from './Icon.svelte';

	/**
	 * @typedef {{ id?: string, label: string, icon?: string, danger?: boolean, disabled?: boolean,
	 *   href?: string, onselect?: () => void, checked?: boolean, hint?: string, separator?: boolean }} MenuItem
	 * @type {{
	 *   items: MenuItem[], label: string, icon?: string, text?: string,
	 *   variant?: 'ghost'|'secondary', size?: 'sm'|'md', align?: 'start'|'end', placement?: 'bottom'|'top',
	 *   trigger?: import('svelte').Snippet<[Record<string, any>]>, header?: import('svelte').Snippet,
	 *   class?: any
	 * }}
	 * Dropdown menu (WAI-ARIA menu button): Enter/Space/↓ open, ↑/↓/Home/End move, letters jump,
	 * Escape closes and returns focus. `{ separator: true }` draws a divider.
	 * Custom trigger: {#snippet trigger(props)}<Button {...props}>…</Button>{/snippet} (spread every prop).
	 */
	let {
		items,
		label,
		icon = 'more-horizontal',
		text,
		variant = 'ghost',
		size = 'md',
		align = 'end',
		placement = 'bottom',
		trigger,
		header,
		class: className
	} = $props();

	const uid = $props.id();
	const triggerId = `menu-${uid}-trigger`;
	const menuId = `menu-${uid}`;
	let open = $state(false);
	let root = $state();
	let menu = $state();

	function itemsEls() {
		return menu ? [...menu.querySelectorAll('[role^="menuitem"]:not([aria-disabled="true"])')] : [];
	}

	async function show(focus = 'first') {
		open = true;
		await tick();
		const els = itemsEls();
		(focus === 'last' ? els.at(-1) : els[0])?.focus();
	}

	function hide(returnFocus = true) {
		if (!open) return;
		open = false;
		if (returnFocus) document.getElementById(triggerId)?.focus();
	}

	function onTriggerKeydown(event) {
		if (event.key === 'ArrowDown' || event.key === 'Enter' || event.key === ' ') {
			event.preventDefault();
			show('first');
		} else if (event.key === 'ArrowUp') {
			event.preventDefault();
			show('last');
		}
	}

	function onMenuKeydown(event) {
		const els = itemsEls();
		const index = els.indexOf(/** @type {HTMLElement} */ (document.activeElement));
		if (event.key === 'ArrowDown') {
			event.preventDefault();
			els[(index + 1) % els.length]?.focus();
		} else if (event.key === 'ArrowUp') {
			event.preventDefault();
			els[(index - 1 + els.length) % els.length]?.focus();
		} else if (event.key === 'Home') {
			event.preventDefault();
			els[0]?.focus();
		} else if (event.key === 'End') {
			event.preventDefault();
			els.at(-1)?.focus();
		} else if (event.key === 'Escape') {
			event.preventDefault();
			event.stopPropagation();
			hide();
		} else if (event.key === 'Tab') {
			hide(false);
		} else if (event.key.length === 1 && /\S/.test(event.key)) {
			const letter = event.key.toLowerCase();
			const ordered = [...els.slice(index + 1), ...els.slice(0, index + 1)];
			ordered.find((el) => el.textContent?.trim().toLowerCase().startsWith(letter))?.focus();
		}
	}

	function choose(item, event) {
		if (item.disabled) {
			event.preventDefault();
			return;
		}
		hide(!item.href);
		item.onselect?.();
	}

	function onWindowPointerdown(event) {
		if (open && root && !root.contains(event.target)) hide(false);
	}

	const triggerProps = $derived({
		id: triggerId,
		'aria-haspopup': 'menu',
		'aria-expanded': open,
		'aria-controls': open ? menuId : undefined,
		onclick: () => (open ? hide() : show('first')),
		onkeydown: onTriggerKeydown
	});
</script>

<svelte:window onpointerdown={onWindowPointerdown} />

<div class={['menu-root', className]} bind:this={root}>
	{#if trigger}
		{@render trigger(triggerProps)}
	{:else}
		<button type="button" class={['menu-trigger', variant, size, { 'has-text': text }]} aria-label={text ? undefined : label} {...triggerProps}>
			{#if icon}<Icon name={icon} size={size === 'sm' ? 14 : 16} />{/if}
			{#if text}<span>{text}</span><Icon name="chevron-down" size={14} />{/if}
		</button>
	{/if}

	{#if open}
		<div
			bind:this={menu}
			class={['menu', `align-${align}`, `place-${placement}`]}
			role="menu"
			id={menuId}
			aria-label={label}
			tabindex="-1"
			onkeydown={onMenuKeydown}
		>
			{#if header}<div class="menu-header" role="presentation">{@render header()}</div>{/if}
			{#each items as item, index (item.id ?? `${index}-${item.label}`)}
				{#if item.separator}
					<div class="separator" role="separator"></div>
				{:else if item.href && !item.disabled}
					<a
						class={['item', { danger: item.danger }]}
						role="menuitem"
						tabindex="-1"
						href={item.href}
						onclick={(event) => choose(item, event)}
					>
						{#if item.icon}<Icon name={item.icon} size={15} />{/if}
						<span class="item-label">{item.label}</span>
						{#if item.hint}<span class="hint">{item.hint}</span>{/if}
					</a>
				{:else}
					<button
						type="button"
						class={['item', { danger: item.danger }]}
						role={item.checked === undefined ? 'menuitem' : 'menuitemcheckbox'}
						aria-checked={item.checked}
						aria-disabled={item.disabled || undefined}
						tabindex="-1"
						onclick={(event) => choose(item, event)}
					>
						{#if item.icon}<Icon name={item.icon} size={15} />{/if}
						<span class="item-label">{item.label}</span>
						{#if item.hint}<span class="hint">{item.hint}</span>{/if}
						{#if item.checked}<Icon name="check" size={14} class="check" />{/if}
					</button>
				{/if}
			{/each}
		</div>
	{/if}
</div>

<style>
	.menu-root {
		position: relative;
		display: inline-flex;
	}

	.menu-trigger {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		gap: 6px;
		width: var(--control-md);
		height: var(--control-md);
		border: 1px solid transparent;
		border-radius: var(--radius);
		color: var(--text-2);
		transition: background-color var(--dur-1) var(--ease-out);
	}

	.menu-trigger.has-text {
		width: auto;
		padding: 0 var(--space-3);
		font-weight: var(--weight-medium);
		color: var(--text-1);
	}

	.menu-trigger.sm {
		width: var(--control-sm);
		height: var(--control-sm);
		border-radius: var(--radius-sm);
	}

	.menu-trigger.sm.has-text {
		width: auto;
		padding: 0 var(--space-2);
		font-size: var(--text-sm);
	}

	.menu-trigger.secondary {
		background: var(--surface-2);
		border-color: var(--line-strong);
	}

	.menu-trigger:hover,
	.menu-trigger[aria-expanded='true'] {
		background: var(--surface-3);
		color: var(--text-1);
	}

	.menu-trigger:focus-visible {
		outline: 2px solid var(--focus-ring);
		outline-offset: 2px;
		border-radius: var(--radius);
	}

	.menu {
		position: absolute;
		z-index: var(--z-dropdown);
		top: calc(100% + 6px);
		min-width: 200px;
		max-width: 320px;
		max-height: min(420px, 70vh);
		overflow: auto;
		padding: 4px;
		border-radius: var(--radius-lg);
		background: var(--surface-2);
		box-shadow: var(--shadow-md);
		animation: menu-in var(--dur-2) var(--ease-out);
		transform-origin: top right;
	}

	.align-start {
		left: 0;
		transform-origin: top left;
	}

	.align-end {
		right: 0;
	}

	.place-top {
		top: auto;
		bottom: calc(100% + 6px);
		transform-origin: bottom left;
	}

	@keyframes menu-in {
		from {
			opacity: 0;
			transform: translateY(-4px);
		}
	}

	.menu:focus {
		outline: none;
	}

	.menu-header {
		padding: var(--space-2) var(--space-3) var(--space-2);
		margin-bottom: 4px;
		border-bottom: 1px solid var(--line);
	}

	.item {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		width: 100%;
		min-height: 32px;
		padding: 0 var(--space-2);
		border-radius: var(--radius-sm);
		color: var(--text-1);
		font-size: var(--text-md);
		text-align: left;
		text-decoration: none;
		cursor: pointer;
	}

	.item :global(.icon) {
		color: var(--text-3);
	}

	.item:hover,
	.item:focus-visible {
		outline: none;
		background: var(--surface-3);
	}

	.item:focus-visible {
		box-shadow: inset 0 0 0 1px var(--focus-ring);
	}

	.item[aria-disabled='true'] {
		opacity: 0.45;
		cursor: not-allowed;
	}

	.item.danger {
		color: var(--danger);
	}

	.item.danger :global(.icon) {
		color: var(--danger);
	}

	.item.danger:hover,
	.item.danger:focus-visible {
		background: var(--danger-soft);
	}

	.item-label {
		flex: 1;
		min-width: 0;
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}

	.hint {
		color: var(--text-3);
		font-size: var(--text-xs);
	}

	.item :global(.check) {
		color: var(--text-1);
	}

	.separator {
		height: 1px;
		margin: 4px -4px;
		background: var(--line);
	}
</style>

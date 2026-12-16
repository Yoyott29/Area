<script>
	import { tick } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { Icon, IconButton, ServiceIcon } from '#lib/ui';
	import { referenceText } from './model.js';

	/**
	 * @type {{ upstream: Array<{id:string,label:string,type:string,service:any,outputs:Array<{key:string,type:string,description?:string}>}>,
	 *   onpick: (text: string) => void, label?: string, size?: 'sm'|'md' }}
	 * "Insert a variable" button + popover listing the outputs of the nodes that run before.
	 */
	let { upstream = [], onpick, label = m.wf_insert_variable(), size = 'sm' } = $props();

	const uid = $props.id();
	let open = $state(false);
	let query = $state('');
	let active = $state(0);
	let trigger = $state();
	let input = $state();
	let pos = $state({ top: 0, left: 0, width: 340, up: false });

	const options = $derived.by(() => {
		const q = query.trim().toLowerCase();
		const list = [];
		for (const node of upstream) {
			for (const output of node.outputs) {
				const hay = `${node.id} ${node.label} ${output.key} ${output.description ?? ''}`.toLowerCase();
				if (!q || hay.includes(q)) list.push({ node, output, text: referenceText(node.id, output.key) });
			}
		}
		if (q && /^[a-z][\w.]*$/i.test(q) && q.includes('.') && !list.some((o) => o.text === `{{${q}}}`)) {
			list.push({ node: null, output: { key: q, type: '', description: m.wf_picker_custom() }, text: `{{${q}}}` });
		}
		return list;
	});

	$effect(() => {
		if (active >= options.length) active = Math.max(0, options.length - 1);
	});

	async function show() {
		const rect = trigger.getBoundingClientRect();
		const width = Math.min(360, window.innerWidth - 16);
		const up = window.innerHeight - rect.bottom < 340 && rect.top > 340;
		pos = {
			width,
			left: Math.max(8, Math.min(rect.right - width, window.innerWidth - width - 8)),
			top: up ? rect.top - 6 : rect.bottom + 6,
			up
		};
		query = '';
		active = 0;
		open = true;
		await tick();
		input?.focus();
	}

	function hide(refocus = true) {
		open = false;
		if (refocus) trigger?.querySelector('button')?.focus();
	}

	function choose(option) {
		if (!option) return;
		onpick(option.text);
		hide();
	}

	function onkeydown(event) {
		if (event.key === 'Escape') {
			event.preventDefault();
			event.stopPropagation();
			hide();
		} else if (event.key === 'ArrowDown') {
			event.preventDefault();
			active = Math.min(options.length - 1, active + 1);
			scrollActive();
		} else if (event.key === 'ArrowUp') {
			event.preventDefault();
			active = Math.max(0, active - 1);
			scrollActive();
		} else if (event.key === 'Enter') {
			event.preventDefault();
			choose(options[active]);
		} else if (event.key === 'Tab') {
			hide(false);
		}
	}

	async function scrollActive() {
		await tick();
		document.getElementById(`${uid}-opt-${active}`)?.scrollIntoView({ block: 'nearest' });
	}

	function onwindowpointer(event) {
		if (!open) return;
		const target = event.target;
		if (target instanceof Node && (trigger?.contains(target) || document.getElementById(`${uid}-pop`)?.contains(target))) return;
		hide(false);
	}

	function typeLabel(type) {
		return type ?? '';
	}
</script>

<svelte:window onpointerdown={onwindowpointer} onresize={() => open && hide(false)} />

<span class="wrap" bind:this={trigger}>
	<IconButton
		icon="variable"
		{label}
		{size}
		variant="ghost"
		pressed={open}
		aria-haspopup="dialog"
		aria-expanded={open}
		onclick={() => (open ? hide() : show())}
	/>
</span>

{#if open}
	<div
		id="{uid}-pop"
		class="pop"
		class:up={pos.up}
		role="dialog"
		aria-label={m.wf_picker_title()}
		tabindex="-1"
		style:top="{pos.top}px"
		style:left="{pos.left}px"
		style:width="{pos.width}px"
		{onkeydown}
	>
		<div class="search">
			<Icon name="search" size={14} />
			<input
				bind:this={input}
				bind:value={query}
				type="text"
				role="combobox"
				aria-expanded="true"
				aria-controls="{uid}-list"
				aria-activedescendant={options.length ? `${uid}-opt-${active}` : undefined}
				aria-label={m.wf_picker_search()}
				placeholder={m.wf_picker_search()}
				autocomplete="off"
				spellcheck="false"
			/>
		</div>
		{#if upstream.length === 0}
			<p class="empty">{m.wf_picker_none()}</p>
		{:else if options.length === 0}
			<p class="empty">{m.wf_picker_no_match()}</p>
		{:else}
			<ul id="{uid}-list" role="listbox" aria-label={m.wf_picker_title()}>
				{#each options as option, index (option.text)}
					{@const first = index === 0 || options[index - 1].node?.id !== option.node?.id}
					{#if first && option.node}
						<li class="group" role="presentation">
							<ServiceIcon service={option.node.service} size="xs" />
							<span class="truncate">{option.node.label}</span>
							<code>{option.node.id}</code>
						</li>
					{/if}
					<!-- svelte-ignore a11y_click_events_have_key_events -->
					<li
						id="{uid}-opt-{index}"
						role="option"
						aria-selected={index === active}
						class:active={index === active}
						onpointerenter={() => (active = index)}
						onclick={() => choose(option)}
									>
						<span class="key">{option.output.key}</span>
						{#if option.output.type}<span class="type">{typeLabel(option.output.type)}</span>{/if}
						{#if option.output.description}<span class="desc truncate">{option.output.description}</span>{/if}
					</li>
				{/each}
			</ul>
		{/if}
		<p class="foot">{m.wf_picker_hint()}</p>
	</div>
{/if}

<style>
	.wrap {
		display: inline-flex;
	}
	.pop {
		position: fixed;
		z-index: var(--z-overlay);
		background: var(--surface-2);
		border: 1px solid var(--line-strong);
		border-radius: var(--radius-lg);
		box-shadow: var(--shadow-lg);
		overflow: hidden;
		display: flex;
		flex-direction: column;
		max-height: 340px;
	}
	.pop.up {
		transform: translateY(-100%);
	}
	.search {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		padding: 0 var(--space-3);
		height: var(--control-lg);
		border-bottom: 1px solid var(--line);
		color: var(--text-3);
		flex: none;
	}
	.search input {
		flex: 1;
		min-width: 0;
		background: none;
		border: 0;
		outline: 0;
		color: var(--text-1);
		font: inherit;
		font-size: var(--text-sm);
	}
	ul {
		list-style: none;
		margin: 0;
		padding: var(--space-1);
		overflow-y: auto;
		flex: 1;
	}
	.group {
		display: flex;
		align-items: center;
		gap: var(--space-2);
		padding: var(--space-2) var(--space-2) var(--space-1);
		font-size: var(--text-xs);
		font-weight: var(--weight-medium);
		color: var(--text-2);
	}
	.group code {
		margin-left: auto;
		font-family: var(--font-mono);
		color: var(--text-3);
	}
	li[role='option'] {
		display: flex;
		align-items: baseline;
		gap: var(--space-2);
		padding: var(--space-1) var(--space-2) var(--space-1) var(--space-8);
		border-radius: var(--radius-sm);
		cursor: pointer;
		font-size: var(--text-sm);
		min-width: 0;
	}
	li.active {
		background: var(--surface-3);
	}
	.key {
		font-family: var(--font-mono);
		color: var(--text-1);
	}
	.type {
		font-family: var(--font-mono);
		font-size: var(--text-xs);
		color: var(--text-3);
		flex: none;
	}
	.desc {
		font-size: var(--text-xs);
		color: var(--text-3);
		min-width: 0;
		flex: 1;
	}
	.empty {
		margin: 0;
		padding: var(--space-4);
		font-size: var(--text-sm);
		color: var(--text-3);
	}
	.foot {
		margin: 0;
		padding: var(--space-2) var(--space-3);
		border-top: 1px solid var(--line);
		font-size: var(--text-xs);
		color: var(--text-3);
		flex: none;
	}
	.truncate {
		overflow: hidden;
		text-overflow: ellipsis;
		white-space: nowrap;
	}
</style>

<script>
	import { m } from '#lib/paraglide/messages.js';
	import Kbd from './Kbd.svelte';
	import { useField } from './field-context.js';
	import { highlight } from './highlight.js';

	/**
	 * @type {{
	 *   value?: string, language?: 'js'|'json'|'text', label?: string, placeholder?: string,
	 *   rows?: number, maxHeight?: string, readonly?: boolean, invalid?: boolean, id?: string,
	 *   onrun?: () => void, runLabel?: string, showHint?: boolean, class?: any, [key: string]: any
	 * }}
	 * Lightweight code field: line numbers, syntax tint, Tab indents (Escape then Tab leaves),
	 * Enter keeps the indentation, Ctrl/Cmd+Enter calls `onrun`. Inside a <Field>, ids are wired.
	 */
	let {
		value = $bindable(''),
		language = 'js',
		label,
		placeholder,
		rows = 8,
		maxHeight = '420px',
		readonly = false,
		invalid = false,
		id,
		onrun,
		runLabel,
		showHint = true,
		class: className,
		...rest
	} = $props();

	const INDENT = '  ';
	const field = useField();
	const uid = $props.id();
	const isInvalid = $derived(invalid || Boolean(field?.invalid));
	const lineCount = $derived((value ?? '').split('\n').length);
	const html = $derived(highlight(value ?? '', language) + ((value ?? '').endsWith('\n') ? ' ' : ''));
	const describedBy = $derived([field?.describedBy, showHint ? `code-${uid}-hint` : null].filter(Boolean).join(' ') || undefined);

	let textarea = $state();
	let escapeArmed = false;

	function replace(start, end, text, selectStart, selectEnd) {
		textarea.focus();
		textarea.setSelectionRange(start, end);
		// execCommand keeps the native undo stack; setRangeText is the fallback.
		if (!document.execCommand?.('insertText', false, text)) {
			textarea.setRangeText(text, start, end, 'end');
			value = textarea.value;
		}
		if (selectStart !== undefined) textarea.setSelectionRange(selectStart, selectEnd ?? selectStart);
	}

	function lineStartOf(text, index) {
		return text.lastIndexOf('\n', index - 1) + 1;
	}

	function onKeydown(event) {
		if (readonly) return;
		const text = textarea.value;
		const { selectionStart: start, selectionEnd: end } = textarea;

		if (event.key === 'Escape') {
			escapeArmed = true;
			return;
		}
		if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
			if (onrun) {
				event.preventDefault();
				onrun();
			}
			return;
		}
		if (event.key === 'Tab' && !event.altKey && !event.ctrlKey && !event.metaKey) {
			if (escapeArmed) {
				escapeArmed = false;
				return;
			}
			event.preventDefault();
			const blockStart = lineStartOf(text, start);
			const multiLine = text.slice(start, end).includes('\n');
			if (event.shiftKey || multiLine) {
				const block = text.slice(blockStart, end);
				const lines = block.split('\n');
				const changed = event.shiftKey
					? lines.map((line) => line.replace(/^ {1,2}/, ''))
					: lines.map((line) => INDENT + line);
				const next = changed.join('\n');
				const firstDelta = changed[0].length - lines[0].length;
				replace(blockStart, end, next, Math.max(blockStart, start + firstDelta), blockStart + next.length);
			} else {
				replace(start, end, INDENT, start + INDENT.length);
			}
			return;
		}
		escapeArmed = false;
		if (event.key === 'Enter' && !event.shiftKey) {
			event.preventDefault();
			const indent = /^[ \t]*/.exec(text.slice(lineStartOf(text, start), start))?.[0] ?? '';
			const opener = /[{[(]\s*$/.test(text.slice(0, start)) ? INDENT : '';
			replace(start, end, '\n' + indent + opener, start + 1 + indent.length + opener.length);
		}
	}
</script>

<div class={['ui-control', 'code-editor', { readonly }, className]} data-invalid={isInvalid} style:--rows={rows}>
	<div class="scroller" style:max-height={maxHeight}>
		<div class="gutter" aria-hidden="true">
			{#each { length: lineCount } as _, index (index)}<span>{index + 1}</span>{/each}
		</div>
		<div class="code">
			<pre aria-hidden="true"><code>{@html html}</code></pre>
			<textarea
				bind:this={textarea}
				bind:value
				id={id ?? field?.id}
				rows="1"
				spellcheck="false"
				autocomplete="off"
				autocapitalize="off"
				wrap="off"
				aria-label={label ?? (field ? undefined : m.common_code_editor_label())}
				aria-describedby={describedBy}
				aria-invalid={isInvalid || undefined}
				aria-multiline="true"
				{placeholder}
				{readonly}
				onkeydown={onKeydown}
				{...rest}
			></textarea>
		</div>
	</div>
	{#if showHint && !readonly}
		<div class="footer" id="code-{uid}-hint">
			<span>{m.common_code_editor_hint()}</span>
			{#if onrun}
				<span class="run-hint"><Kbd keys={['Ctrl', '↵']} /> {runLabel ?? ''}</span>
			{/if}
		</div>
	{/if}
</div>

<style>
	.code-editor {
		--line: 20px;
		--pad-y: 10px;
		display: flex;
		flex-direction: column;
		overflow: hidden;
		background: var(--surface-1);
	}

	.scroller {
		display: flex;
		overflow: auto;
		min-height: calc(var(--rows) * var(--line) + 2 * var(--pad-y));
	}

	.gutter {
		position: sticky;
		left: 0;
		z-index: 1;
		display: flex;
		flex-direction: column;
		flex: none;
		min-width: 40px;
		padding: var(--pad-y) var(--space-2) var(--pad-y) var(--space-3);
		border-right: 1px solid var(--line-faint);
		background: var(--surface-1);
		color: var(--text-4);
		font-family: var(--font-mono);
		font-size: 12px;
		line-height: var(--line);
		text-align: right;
		user-select: none;
		font-variant-numeric: tabular-nums;
	}

	.code {
		position: relative;
		display: grid;
		flex: 1;
		width: max-content;
		min-width: 0;
	}

	pre,
	textarea {
		grid-area: 1 / 1;
		margin: 0;
		padding: var(--pad-y) var(--space-3);
		border: 0;
		font-family: var(--font-mono);
		font-size: 13px;
		font-variant-ligatures: none;
		line-height: var(--line);
		letter-spacing: 0;
		white-space: pre;
		tab-size: 2;
		overflow-wrap: normal;
	}

	pre {
		min-width: 100%;
		color: var(--text-1);
		pointer-events: none;
	}

	textarea {
		width: 100%;
		height: 100%;
		min-height: calc(var(--rows) * var(--line) + 2 * var(--pad-y));
		resize: none;
		overflow: hidden;
		outline: none;
		background: transparent;
		color: transparent;
		caret-color: var(--text-1);
	}

	textarea::placeholder {
		color: var(--text-3);
	}

	textarea::selection {
		background: var(--selection);
		color: transparent;
	}

	.footer {
		display: flex;
		align-items: center;
		justify-content: space-between;
		gap: var(--space-3);
		padding: 6px var(--space-3);
		border-top: 1px solid var(--line-faint);
		color: var(--text-3);
		font-size: var(--text-xs);
	}

	.run-hint {
		display: inline-flex;
		align-items: center;
		gap: 6px;
		flex: none;
	}

	.code :global(.tk-comment) {
		color: var(--code-comment);
		font-style: italic;
	}

	.code :global(.tk-string) {
		color: var(--code-string);
	}

	.code :global(.tk-number) {
		color: var(--code-number);
	}

	.code :global(.tk-keyword) {
		color: var(--code-keyword);
	}

	.code :global(.tk-builtin) {
		color: var(--info);
	}

	.code :global(.tk-key) {
		color: var(--code-key);
	}

	.code :global(.tk-ref) {
		color: var(--code-ref);
		background: var(--accent-softer);
		border-radius: 3px;
	}
</style>

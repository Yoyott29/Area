<script>
	import { ICONS } from './icons.js';

	/**
	 * @type {{ name: string, size?: number|string, stroke?: number, label?: string, class?: any, [key: string]: any }}
	 * Decorative by default (aria-hidden). Pass `label` when the icon alone carries meaning.
	 */
	let { name, size = 16, stroke = 1.75, label, class: className, ...rest } = $props();

	const markup = $derived(ICONS[name] ?? ICONS['help-circle']);
</script>

<svg
	class={['icon', className]}
	width={size}
	height={size}
	viewBox="0 0 24 24"
	fill="none"
	stroke="currentColor"
	stroke-width={stroke}
	stroke-linecap="round"
	stroke-linejoin="round"
	role={label ? 'img' : undefined}
	aria-label={label}
	aria-hidden={label ? undefined : 'true'}
	focusable="false"
	{...rest}
>
	{@html markup}
</svg>

<style>
	.icon {
		flex: none;
		display: inline-block;
		vertical-align: middle;
	}
</style>

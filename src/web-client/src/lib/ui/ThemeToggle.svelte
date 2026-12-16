<script>
	import { m } from '#lib/paraglide/messages.js';
	import { theme } from '#lib/state/theme.svelte.js';
	import IconButton from './IconButton.svelte';

	/** @type {{ size?: 'sm'|'md', tooltipPlacement?: 'top'|'bottom'|'left'|'right' }} */
	let { size = 'md', tooltipPlacement = 'top' } = $props();

	const dark = $derived(theme.current === 'dark');
</script>

<IconButton
	icon={dark ? 'sun' : 'moon'}
	label={dark ? m.common_theme_switch_to_light() : m.common_theme_switch_to_dark()}
	{size}
	{tooltipPlacement}
	onclick={() => theme.toggle()}
/>

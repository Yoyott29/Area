<script>
	/** @type {{ name?: string, size?: number, class?: any }} Initials from a name or email. Decorative. */
	let { name = '', size = 28, class: className } = $props();

	const initials = $derived.by(() => {
		const base = name.includes('@') ? name.split('@')[0] : name;
		const parts = base.split(/[\s._-]+/).filter(Boolean);
		const letters = parts.length > 1 ? parts[0][0] + parts[1][0] : base.slice(0, 2);
		return letters.toUpperCase() || '?';
	});
</script>

<span class={['avatar', className]} style:--size="{size}px" aria-hidden="true">{initials}</span>

<style>
	.avatar {
		display: inline-flex;
		align-items: center;
		justify-content: center;
		flex: none;
		width: var(--size);
		height: var(--size);
		border-radius: 50%;
		background: var(--surface-3);
		border: 1px solid var(--line-strong);
		color: var(--text-1);
		font-size: calc(var(--size) * 0.38);
		font-weight: var(--weight-semibold);
		letter-spacing: 0;
		user-select: none;
	}
</style>

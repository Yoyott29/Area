<script>
	let { children, ariaLabel, pressed, onclick } = $props();
</script>

<button
	class="action-button"
	type="button"
	aria-label={ariaLabel}
	aria-pressed={pressed}
	{onclick}
>
	{@render children()}
</button>

<style>
	.action-button {
		min-width: 2.75rem;
		min-height: 2.75rem;
		padding: 0.6rem 0.85rem;
		border: 1px solid #53675e;
		border-radius: 0.5rem;
		background: #18211d;
		color: #d8e4de;
		font: inherit;
		font-weight: 700;
		cursor: pointer;
	}

	.action-button:hover,
	.action-button[aria-pressed='true'] {
		border-color: #ff8a3d;
		color: #ffb17e;
	}

	.action-button:focus-visible {
		outline: 3px solid #ff8a3d;
		outline-offset: 3px;
	}
</style>

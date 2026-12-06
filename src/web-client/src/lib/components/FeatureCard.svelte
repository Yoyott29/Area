<script>
	let { title, description } = $props();
</script>

<article class="feature-card">
	<h3>{title}</h3>
	<p>{description}</p>
</article>

<style>
	.feature-card {
		padding: 1.25rem;
		border: 1px solid #293a32;
		border-radius: 0.75rem;
		background: #111915;
	}

	h3 {
		margin: 0;
		color: #ffb17e;
		font-family: var(--font-display);
		font-size: 1.15rem;
	}

	p {
		margin: 0.75rem 0 0;
		color: #aab9b1;
		line-height: 1.6;
	}
</style>

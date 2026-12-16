<script>
	/**
	 * @type {{ size?: number, wordmark?: boolean, animated?: boolean, class?: any }}
	 * The AREA mark: a source node wired to an orange node (the signal arriving). Decorative;
	 * wrap it in a link with an aria-label.
	 */
	let { size = 24, wordmark = true, animated = false, class: className } = $props();
</script>

<span class={['logo', { animated }, className]} style:--logo-size="{size}px">
	<svg width={size} height={size} viewBox="0 0 24 24" aria-hidden="true" focusable="false">
		<rect class="frame" x="0.75" y="0.75" width="22.5" height="22.5" rx="6.5" />
		<circle class="source" cx="7.5" cy="7.75" r="2.3" />
		<path class="wire" d="M9.8 7.75H13a3.5 3.5 0 0 1 3.5 3.5v2.1" />
		<circle class="target" cx="16.5" cy="16.4" r="2.7" />
	</svg>
	{#if wordmark}<span class="word">AREA</span>{/if}
</span>

<style>
	.logo {
		display: inline-flex;
		align-items: center;
		gap: calc(var(--logo-size) * 0.4);
		color: var(--text-1);
	}

	svg {
		flex: none;
	}

	.frame {
		fill: var(--surface-3);
		stroke: var(--line-strong);
		stroke-width: 1;
	}

	.source {
		fill: none;
		stroke: var(--text-1);
		stroke-width: 1.6;
	}

	.wire {
		fill: none;
		stroke: var(--text-2);
		stroke-width: 1.6;
		stroke-linecap: round;
	}

	.animated .wire {
		stroke-dasharray: 2 2.2;
		animation: flow 1.2s linear infinite;
	}

	@keyframes flow {
		to {
			stroke-dashoffset: -8.4;
		}
	}

	.target {
		fill: var(--accent);
	}

	.word {
		font-size: calc(var(--logo-size) * 0.66);
		font-weight: var(--weight-medium);
		letter-spacing: -0.01em;
		line-height: 1;
	}
</style>

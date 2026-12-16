<script>
	/**
	 * @type {{ tone?: 'accent'|'then'|'else'|'logic'|'muted', broken?: boolean, animated?: boolean,
	 *   ports?: boolean, duration?: string, delay?: string, class?: any }}
	 * The AREA "signal": a dashed connector with a pulse travelling along it. Decorative.
	 * Fills its container's width; give the parent a width. `broken` shows a lost signal (errors).
	 */
	let {
		tone = 'accent',
		broken = false,
		animated = true,
		ports = false,
		duration = 'var(--dur-signal)',
		delay = '0s',
		class: className
	} = $props();
</script>

<span
	class={['signal', `tone-${tone}`, { broken, animated, ports }, className]}
	style:--signal-duration={duration}
	style:--signal-delay={delay}
	aria-hidden="true"
>
	<span class="track"></span>
	{#if broken}<span class="break"></span>{/if}
	{#if animated}<span class="pulse"></span>{/if}
</span>

<style>
	.signal {
		--tone: var(--accent);
		position: relative;
		display: block;
		width: 100%;
		min-width: 24px;
		height: 8px;
		container-type: inline-size;
		overflow: visible;
	}

	.tone-then {
		--tone: var(--branch-then);
	}

	.tone-else {
		--tone: var(--branch-else);
	}

	.tone-logic {
		--tone: var(--node-logic);
	}

	.tone-muted {
		--tone: var(--text-3);
	}

	.track {
		position: absolute;
		left: 0;
		right: 0;
		top: 50%;
		height: 1px;
		background: repeating-linear-gradient(90deg, var(--line-hover) 0 4px, transparent 4px 8px);
	}

	.ports::before,
	.ports::after {
		content: '';
		position: absolute;
		top: 50%;
		width: 7px;
		height: 7px;
		margin-top: -3px;
		border-radius: 50%;
		background: var(--bg);
		border: 1.5px solid var(--line-hover);
		z-index: 1;
	}

	.ports::before {
		left: -3px;
	}

	.ports::after {
		right: -3px;
		border-color: var(--tone);
	}

	.pulse {
		position: absolute;
		top: calc(50% - 1px);
		left: 0;
		width: 6px;
		height: 3px;
		border-radius: 3px;
		background: var(--tone);
		transform: translateX(-8px);
		animation: travel var(--signal-duration) var(--ease-in-out) var(--signal-delay) infinite;
	}

	@keyframes travel {
		0% {
			transform: translateX(-8px);
			opacity: 0;
		}
		12% {
			opacity: 1;
		}
		88% {
			opacity: 1;
		}
		100% {
			transform: translateX(100cqw);
			opacity: 0;
		}
	}

	.broken .track {
		right: 54%;
	}

	.broken .track + .break {
		position: absolute;
		top: 50%;
		left: 50%;
		width: 9px;
		height: 9px;
		margin: -4.5px 0 0 -4.5px;
		background:
			linear-gradient(45deg, transparent 43%, var(--danger) 43% 57%, transparent 57%),
			linear-gradient(-45deg, transparent 43%, var(--danger) 43% 57%, transparent 57%);
	}

	.broken .pulse {
		--tone: var(--danger);
		animation-name: travel-broken;
	}

	@keyframes travel-broken {
		0% {
			transform: translateX(-8px);
			opacity: 0;
		}
		15% {
			opacity: 1;
		}
		55% {
			transform: translateX(calc(50cqw - 10px));
			opacity: 1;
		}
		75%,
		100% {
			transform: translateX(calc(50cqw - 10px));
			opacity: 0;
		}
	}

	@media (prefers-reduced-motion: reduce) {
		.pulse {
			display: none;
		}
	}
</style>

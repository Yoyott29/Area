<script>
	import { MediaQuery } from 'svelte/reactivity';
	import { m } from '#lib/paraglide/messages.js';
	import { Icon, ServiceIcon } from '#lib/ui';

	// Coordinates share one 560 x 380 space: SVG wires and HTML nodes (in %) scale together.
	const W = 560;
	const H = 380;
	const CYCLE = 6;
	const wires = {
		in: 'M150 180 H205',
		then1: 'M345 180 C380 180 380 48 410 48',
		then2: 'M345 180 C380 180 380 128 410 128',
		else1: 'M345 180 C380 180 380 332 410 332'
	};
	// Signal travel window per wire, as fractions of the cycle.
	// The one live signal: trigger -> condition, then it splits onto the two "then" cables.
	const signals = [
		{ d: wires.in, a: 0.04, b: 0.2 },
		{ d: wires.then1, a: 0.26, b: 0.46 },
		{ d: wires.then2, a: 0.26, b: 0.46 }
	];
	// Jacks sit at both ends of every cable. Filled = on the active path.
	const jacks = [
		{ x: 150, y: 180, on: true },
		{ x: 205, y: 180, on: true },
		{ x: 345, y: 180, on: true },
		{ x: 410, y: 48, on: true },
		{ x: 410, y: 128, on: true },
		{ x: 410, y: 332, on: false }
	];

	const reduced = new MediaQuery('prefers-reduced-motion: reduce');

	const pct = (value, total) => `${(value / total) * 100}%`;
	const box = (x, y, w, h) => `left:${pct(x, W)};top:${pct(y, H)};width:${pct(w, W)};height:${pct(h, H)}`;
</script>

<div class="hero-flow" role="img" aria-label={m.landing_flow_label()}>
	<div class="stage" aria-hidden="true">
		<svg viewBox="0 0 {W} {H}" focusable="false">
			{#each Object.entries(wires) as [key, d] (key)}
				<path class="wire" class:live={key !== 'else1'} {d} />
			{/each}
			<text class="tag" x="366" y="28" text-anchor="middle">{m.common_branch_then()}</text>
			<text class="tag" x="396" y="292">{m.common_branch_else()}</text>
			{#each jacks as j (`${j.x}-${j.y}`)}
				<circle class="jack" class:on={j.on} cx={j.x} cy={j.y} r="4.5" />
			{/each}
			{#if !reduced.current}
				{#each signals as s, i (i)}
					<circle r="3.5" class="pulse" opacity="0">
						<animateMotion
							dur="{CYCLE}s"
							repeatCount="indefinite"
							path={s.d}
							calcMode="linear"
							keyPoints="0;0;1;1"
							keyTimes="0;{s.a};{s.b};1"
						/>
						<animate
							attributeName="opacity"
							dur="{CYCLE}s"
							repeatCount="indefinite"
							values="0;0;1;1;0;0"
							keyTimes="0;{s.a};{s.a + 0.01};{s.b - 0.01};{s.b};1"
						/>
					</circle>
				{/each}
			{/if}
		</svg>

		<div class="node" style={box(0, 148, 150, 64)}>
			<ServiceIcon icon="github" color="#181717" name="GitHub" size="sm" />
			<span class="text"><strong>GitHub</strong><small>{m.landing_flow_trigger()}</small></span>
		</div>
		<div class="node" style={box(205, 152, 140, 56)}>
			<span class="logic-icon"><Icon name="split" size={16} /></span>
			<span class="text"><strong>{m.common_kind_condition()}</strong><small class="mono">{m.landing_flow_condition()}</small></span>
		</div>
		<div class="node" style={box(410, 20, 150, 56)}>
			<ServiceIcon icon="discord" color="#5865F2" name="Discord" size="sm" />
			<span class="text"><strong>Discord</strong><small>{m.landing_flow_message()}</small></span>
		</div>
		<div class="node" style={box(410, 100, 150, 56)}>
			<ServiceIcon icon="gmail" color="#EA4335" name="Gmail" size="sm" />
			<span class="text"><strong>Gmail</strong><small>{m.landing_flow_email()}</small></span>
		</div>
		<div class="node idle" style={box(410, 304, 150, 56)}>
			<ServiceIcon icon="discord" color="#5865F2" name="Discord" size="sm" />
			<span class="text"><strong>Discord</strong><small>{m.landing_flow_message()}</small></span>
		</div>
	</div>
</div>

<style>
	/* A rack panel: surface step and hairline, no shadow, no glow */
	.hero-flow {
		position: relative;
		padding: var(--space-6);
		border: 1px solid var(--line-strong);
		border-radius: var(--radius-xl);
		background: var(--surface-1);
	}
	.stage {
		position: relative;
		aspect-ratio: 560 / 380;
		container-type: inline-size;
	}
	svg {
		position: absolute;
		inset: 0;
		width: 100%;
		height: 100%;
		overflow: visible;
	}
	.wire {
		fill: none;
		stroke: var(--line-hover);
		stroke-width: 1.5;
		stroke-linecap: round;
	}
	.wire.live {
		stroke: var(--text-3);
	}
	.tag {
		font-family: var(--font-mono);
		font-size: 10px;
		fill: var(--text-3);
	}
	.jack {
		fill: var(--surface-1);
		stroke: var(--text-3);
		stroke-width: 1.5;
	}
	.jack.on {
		fill: var(--text-2);
		stroke: var(--text-2);
	}
	.pulse {
		fill: var(--accent);
	}
	.node {
		position: absolute;
		display: flex;
		align-items: center;
		gap: 3cqw;
		padding: 0 2.4cqw;
		border: 1px solid var(--line-strong);
		border-radius: var(--radius-lg);
		background: var(--surface-2);
		min-width: 0;
	}
	.node.idle {
		background: transparent;
		border-color: var(--line);
	}
	.node.idle .text {
		opacity: 0.7;
	}
	.text {
		display: flex;
		flex-direction: column;
		min-width: 0;
	}
	strong {
		color: var(--text-1);
		font-weight: var(--weight-medium);
		font-size: clamp(10px, 2.5cqw, 14px);
		line-height: 1.2;
	}
	small {
		color: var(--text-3);
		font-size: clamp(9px, 2.1cqw, 12px);
		line-height: 1.3;
		white-space: nowrap;
		overflow: hidden;
		text-overflow: ellipsis;
	}
	small.mono {
		font-size: clamp(8px, 1.8cqw, 11px);
	}
	.logic-icon {
		display: inline-grid;
		place-items: center;
		flex: none;
		width: 24px;
		height: 24px;
		border-radius: var(--radius-sm);
		background: var(--surface-3);
		color: var(--text-2);
	}
	@media (max-width: 520px) {
		.hero-flow {
			padding: var(--space-3);
		}
		.node :global(.service-icon),
		.logic-icon {
			display: none;
		}
	}
</style>

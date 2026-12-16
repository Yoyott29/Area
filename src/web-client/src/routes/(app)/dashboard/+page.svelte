<script>
	import { onMount } from 'svelte';
	import { m } from '#lib/paraglide/messages.js';
	import { isAbortError } from '#lib/api/client.js';
	import { getStats, listRuns } from '#lib/api/runs.js';
	import { formatDay, formatNumber, formatRelative } from '#lib/format.js';
	import { href } from '#lib/nav.js';
		import { Button, Card, EmptyState, ErrorState, Icon, PageMeta, Skeleton, StatusPill } from '#lib/ui';

	let stats = $state.raw(null);
	let recent = $state.raw([]);
	let failures = $state.raw([]);
	let status = $state('loading');
	let error = $state.raw(null);
	let controller;

	async function load() {
		controller?.abort();
		controller = new AbortController();
		const { signal } = controller;
		status = 'loading';
		try {
			const [s, r, f] = await Promise.all([
				getStats(signal),
				listRuns({ limit: 8, signal }),
				listRuns({ limit: 5, status: 'failed', signal })
			]);
			stats = s;
			recent = r;
			failures = f;
			status = 'ready';
		} catch (e) {
			if (isAbortError(e)) return;
			error = e;
			status = 'error';
		}
	}

	onMount(() => {
		load();
		return () => controller?.abort();
	});

	const dayTotal = (d) => (d ? d.succeeded + d.failed : 0);
	const today = $derived(stats?.runsPerDay?.at(-1) ?? null);
	const yesterday = $derived(stats?.runsPerDay?.at(-2) ?? null);
	const pct = (d) => (d && dayTotal(d) > 0 ? Math.round((d.succeeded / dayTotal(d)) * 100) : null);

	function delta(now, before, { unit = '', better = 'up' } = {}) {
		if (before == null || now == null) return null;
		const diff = now - before;
		if (diff === 0) return { text: m.dashboard_delta_same(), tone: '' };
		const text = `${diff > 0 ? '+' : '−'}${formatNumber(Math.abs(diff))}${unit} ${m.dashboard_delta_vs()}`;
		const good = better === 'up' ? diff > 0 : diff < 0;
		return { text, tone: good ? 'good' : 'bad' };
	}

	const kpis = $derived.by(() => {
		if (!stats) return [];
		const rate = pct(today);
		const prevRate = pct(yesterday);
		return [
			{
				label: m.dashboard_kpi_runs(),
				value: formatNumber(dayTotal(today)),
				change: delta(dayTotal(today), yesterday ? dayTotal(yesterday) : null, { better: 'up' })
			},
			{
				label: m.dashboard_kpi_success(),
				value: rate === null ? '–' : `${rate} %`,
				change: rate === null ? { text: m.dashboard_kpi_no_data(), tone: '' } : delta(rate, prevRate, { unit: ' pt' })
			},
			{
				label: m.dashboard_kpi_failures(),
				value: formatNumber(today?.failed ?? 0),
				key: (today?.failed ?? 0) > 0,
				change: delta(today?.failed ?? 0, yesterday?.failed ?? null, { better: 'down' })
			},
			{
				label: m.dashboard_kpi_workflows(),
				value: formatNumber(stats.areas),
				change: { text: m.dashboard_kpi_active_of({ count: stats.enabledAreas }), tone: '' }
			}
		];
	});

	// Chart geometry (viewBox units).
	let width = $state(960);
	const CW = $derived(Math.max(width, 260));
	const CH = 240;
	const PAD = { l: 32, r: 0, t: 8, b: 28 };
	const days = $derived(stats?.runsPerDay ?? []);
	const total = $derived(days.reduce((sum, d) => sum + d.succeeded + d.failed, 0));
	const totalFailed = $derived(days.reduce((sum, d) => sum + d.failed, 0));
	const yMax = $derived.by(() => {
		const peak = Math.max(0, ...days.map((d) => d.succeeded + d.failed));
		if (peak <= 4) return 4;
		const step = 10 ** Math.floor(Math.log10(peak));
		return Math.ceil(peak / step) * step;
	});
	const slot = $derived((CW - PAD.l - PAD.r) / Math.max(days.length, 1));
	const barW = $derived(Math.min(slot * 0.56, 40));
	const plotH = CH - PAD.t - PAD.b;
	const scale = (n) => (n / yMax) * plotH;
	const ticks = $derived([0, 0.5, 1].map((f) => Math.round(yMax * f)));

	let active = $state(-1);
	const activeDay = $derived(active >= 0 ? days[active] : null);
	const tipLeft = $derived(active >= 0 ? ((PAD.l + slot * (active + 0.5)) / CW) * 100 : 0);

	function dayLabel(d) {
		return formatDay(`${d.date}T12:00:00`);
	}
	function barLabel(d) {
		return m.dashboard_chart_bar({ date: dayLabel(d), succeeded: d.succeeded, failed: d.failed });
	}
	function tickLabel(i) {
		const d = days[i];
		return d ? d.date.slice(5).replace('-', '/') : '';
	}

	const noWorkflow = $derived(stats && stats.areas === 0);
	const noConnection = $derived(stats && stats.connections === 0);
	const showStart = $derived(noWorkflow || noConnection);
</script>

<PageMeta title={m.dashboard_title()} />

<div class="page">
	<header class="head">
		<h2 class="display">{m.dashboard_period_today()}</h2>
	</header>

	{#if status === 'loading'}
		<div class="kpis" aria-busy="true">
			{#each [0, 1, 2, 3] as n (n)}
				<Card><Skeleton width="60%" height="12px" /><Skeleton width="40%" height="28px" /></Card>
			{/each}
		</div>
		<Skeleton height="260px" />
		<div class="cols"><Skeleton height="260px" /><Skeleton height="260px" /></div>
	{:else if status === 'error'}
		<ErrorState {error} onretry={load} />
	{:else}
		<section class="kpis" aria-label={m.dashboard_kpi_label()}>
			{#each kpis as kpi (kpi.label)}
				<div class="kpi">
					<span class="kpi-label">{kpi.label}</span>
					<span class="kpi-value tabular" class:key={kpi.key}>{kpi.value}</span>
					<span class="kpi-change mono tabular {kpi.change?.tone ?? ''}">{kpi.change?.text ?? ''}</span>
				</div>
			{/each}
		</section>

		{#if showStart}
			<section class="section onboard">
				<div class="section-head">
					<h2 class="section-title">{m.dashboard_start_title()}</h2>
					<span class="mono subtle">{m.dashboard_start_hint()}</span>
				</div>
				<ol class="checklist">
					<li class:done={!noConnection}>
						<span class="check" aria-hidden="true">{#if !noConnection}<Icon name="check" size={12} />{/if}</span>
						<div class="grow">
							<strong>{m.dashboard_start_connect()}</strong>
							<span class="muted">{m.dashboard_start_connect_text()}</span>
						</div>
						{#if noConnection}
							<Button size="sm" variant="secondary" href={href('/services')}>{m.dashboard_quick_connect()}</Button>
						{:else}
							<span class="sr-only">{m.dashboard_start_done()}</span>
						{/if}
					</li>
					<li class:done={!noWorkflow}>
						<span class="check" aria-hidden="true">{#if !noWorkflow}<Icon name="check" size={12} />{/if}</span>
						<div class="grow">
							<strong>{m.dashboard_start_create()}</strong>
							<span class="muted">{m.dashboard_start_create_text()}</span>
						</div>
						{#if noWorkflow}
							<Button size="sm" variant="secondary" href={href('/workflows/new')}>{m.dashboard_quick_new()}</Button>
						{:else}
							<span class="sr-only">{m.dashboard_start_done()}</span>
						{/if}
					</li>
				</ol>
			</section>
		{/if}

		<section class="section">
			<div class="section-head row">
				<h2 class="section-title">{m.dashboard_chart_title()}</h2>
				<span class="spacer"></span>
				<ul class="legend">
					<li><i class="sw ok"></i>{m.dashboard_chart_succeeded()}</li>
					<li><i class="sw ko"></i>{m.dashboard_chart_failed()}</li>
				</ul>
			</div>
			<Card>
				<div class="chart" bind:clientWidth={width} onmouseleave={() => (active = -1)} role="presentation">
					<svg
						viewBox="0 0 {CW} {CH}"
						role="group"
						aria-label={m.dashboard_chart_summary({ runs: total, failed: totalFailed })}
					>
						{#each ticks as t (t)}
							<line class="grid" x1={PAD.l} x2={CW - PAD.r} y1={PAD.t + plotH - scale(t)} y2={PAD.t + plotH - scale(t)} />
							<text class="axis" x={PAD.l - 6} y={PAD.t + plotH - scale(t) + 3} text-anchor="end">{t}</text>
						{/each}
						{#each days as d, i (d.date)}
							{@const x = PAD.l + slot * i + (slot - barW) / 2}
							{@const hOk = scale(d.succeeded)}
							{@const hKo = scale(d.failed)}
							<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
							<g
								class="bar"
								class:on={active === i}
								class:today={i === days.length - 1}
								role="img"
								tabindex="0"
								aria-label={barLabel(d)}
								onmouseenter={() => (active = i)}
								onfocus={() => (active = i)}
								onblur={() => (active = -1)}
							>
								<rect class="hit" x={PAD.l + slot * i} y={PAD.t} width={slot} height={plotH} />
								{#if hOk > 0}<rect class="ok" {x} y={PAD.t + plotH - hOk} width={barW} height={hOk} rx="1" />{/if}
								{#if hKo > 0}<rect class="ko" {x} y={PAD.t + plotH - hOk - hKo} width={barW} height={hKo} rx="1" />{/if}
								{#if hOk + hKo === 0}<rect class="zero" {x} y={PAD.t + plotH - 2} width={barW} height="2" rx="1" />{/if}
							</g>
							{#if (days.length - 1 - i) % (CW < 520 ? 4 : 2) === 0 || days.length < 8}
								<text class="axis" class:now={i === days.length - 1} x={PAD.l + slot * (i + 0.5)} y={CH - 8} text-anchor="middle">{tickLabel(i)}</text>
							{/if}
						{/each}
					</svg>
					{#if activeDay}
						<div class="tip" style:left="{tipLeft}%" aria-hidden="true">
							<strong>{dayLabel(activeDay)}</strong>
							<span><i class="sw ok"></i>{m.dashboard_chart_succeeded()} {activeDay.succeeded}</span>
							<span><i class="sw ko"></i>{m.dashboard_chart_failed()} {activeDay.failed}</span>
						</div>
					{/if}
				</div>
				<table class="sr-only">
					<caption>{m.dashboard_chart_table()}</caption>
					<thead>
						<tr><th>{m.dashboard_chart_day()}</th><th>{m.dashboard_chart_succeeded()}</th><th>{m.dashboard_chart_failed()}</th></tr>
					</thead>
					<tbody>
						{#each days as d (d.date)}
							<tr><td>{dayLabel(d)}</td><td>{d.succeeded}</td><td>{d.failed}</td></tr>
						{/each}
					</tbody>
				</table>
			</Card>
		</section>

		<div class="cols">
			<section class="section">
				<div class="section-head row">
					<h2 class="section-title">{m.dashboard_recent_title()}</h2>
					<span class="spacer"></span>
					<Button size="sm" variant="ghost" iconRight="arrow-right" href={href('/logs')}>{m.dashboard_recent_all()}</Button>
				</div>
				{#if recent.length === 0}
					<EmptyState icon="history" size="sm" title={m.dashboard_recent_empty_title()} description={m.dashboard_recent_empty_text()} />
				{:else}
					<ul class="list">
						{#each recent as run (run.id)}
							<li>
								<a href={href(`/workflows/${run.areaId}`)}>
									<span class="truncate grow">{run.areaName}</span>
									<span class="subtle when mono">{formatRelative(run.createdAt)}</span>
									{#if run.status === 'succeeded'}<span class="subtle ok-text">{m.common_status_succeeded()}</span>{:else}<StatusPill status={run.status} size="sm" />{/if}
								</a>
							</li>
						{/each}
					</ul>
				{/if}
			</section>

			<section class="section">
				<div class="section-head"><h2 class="section-title">{m.dashboard_failures_title()}</h2></div>
				{#if failures.length === 0}
					<EmptyState icon="check-circle" size="sm" title={m.dashboard_failures_empty_title()} description={m.dashboard_failures_empty_text()} />
				{:else}
					<ul class="list">
						{#each failures as run (run.id)}
							<li>
								<a href={href(`/workflows/${run.areaId}`)}>
									<span class="stack tight grow">
										<span class="truncate">{run.areaName}</span>
										<code class="mono code">{run.errorCode ?? m.dashboard_failures_code_unknown()}</code>
									</span>
									<span class="subtle when mono">{formatRelative(run.createdAt)}</span>
								</a>
							</li>
						{/each}
					</ul>
				{/if}
			</section>
		</div>

		{#if !showStart}
			<section class="quick" aria-label={m.dashboard_quick_title()}>
				<Button variant="primary" size="sm" icon="plus" href={href('/workflows/new')}>{m.dashboard_quick_new()}</Button>
				<Button size="sm" icon="canvas" href={href('/editor/new')}>{m.dashboard_quick_canvas()}</Button>
				<Button size="sm" icon="plug" href={href('/services')}>{m.dashboard_quick_connect()}</Button>
			</section>
		{/if}
	{/if}
</div>

<style>
	.section-head {
		align-items: center;
		min-height: var(--control-sm);
	}
	.head {
		display: flex;
		align-items: baseline;
		gap: var(--space-3);
		flex-wrap: wrap;
	}
	.head h2 {
		margin: 0;
		font-size: var(--text-2xl);
	}
	.kpis {
		display: grid;
		grid-template-columns: repeat(4, minmax(0, 1fr));
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
	}
	.kpi {
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
		padding: var(--space-4) var(--space-5);
		min-width: 0;
	}
	.kpi + .kpi {
		border-left: 1px solid var(--line-faint);
	}
	.kpi-label {
		color: var(--text-2);
		font-size: var(--text-xs);
	}
	.kpi-value {
		font-size: var(--text-3xl);
		font-weight: var(--weight-medium);
		letter-spacing: var(--tracking-snug);
		line-height: 1.15;
	}
	.kpi-value.key {
		color: var(--accent-text);
	}
	.kpi-change {
		min-height: var(--space-4);
		color: var(--text-3);
		font-size: var(--text-xs);
	}
	.kpi-change.good {
		color: var(--success);
	}
	.kpi-change.bad {
		color: var(--text-2);
	}
	@media (max-width: 720px) {
		.kpis {
			grid-template-columns: repeat(2, minmax(0, 1fr));
		}
		.kpi:nth-child(3) {
			border-left: 0;
		}
		.kpi:nth-child(n + 3) {
			border-top: 1px solid var(--line-faint);
		}
	}
	.legend {
		display: flex;
		gap: var(--space-4);
		margin: 0;
		padding: 0;
		list-style: none;
		color: var(--text-3);
		font-family: var(--font-mono);
		font-size: var(--text-xs);
	}
	.legend li,
	.tip span {
		display: inline-flex;
		align-items: center;
		gap: var(--space-2);
	}
	.sw {
		display: inline-block;
		width: 8px;
		height: 8px;
		border-radius: 2px;
	}
	.sw.ok {
		background: var(--bar-ok);
	}
	.sw.ko {
		background: var(--accent);
	}
	.page {
		--bar-ok: color-mix(in srgb, var(--text-1) 26%, transparent);
		--bar-now: color-mix(in srgb, var(--text-1) 52%, transparent);
	}
	.chart {
		position: relative;
	}
	svg {
		display: block;
		width: 100%;
		height: auto;
		overflow: visible;
	}
	.grid {
		stroke: var(--line);
		stroke-width: 1;
	}
	.axis {
		fill: var(--text-3);
		font-family: var(--font-mono);
		font-size: 10px;
	}
	.axis.now {
		fill: var(--text-1);
	}
	.bar {
		outline: none;
		cursor: default;
	}
	.hit {
		fill: transparent;
	}
	.bar.on .hit {
		fill: var(--line-faint);
	}
	.bar:focus-visible .hit {
		stroke: var(--focus-ring);
		stroke-width: 1.5;
	}
	.ok {
		fill: var(--bar-ok);
	}
	.today .ok {
		fill: var(--bar-now);
	}
	.ko {
		fill: var(--accent);
	}
	.zero {
		fill: var(--line-strong);
	}
	.tip {
		position: absolute;
		top: 0;
		display: flex;
		flex-direction: column;
		gap: var(--space-1);
		padding: var(--space-2) var(--space-3);
		transform: translateX(-50%);
		border: 1px solid var(--line-strong);
		border-radius: var(--radius);
		background: var(--surface-3);
		font-size: var(--text-xs);
		white-space: nowrap;
		pointer-events: none;
	}
	.cols {
		display: grid;
		grid-template-columns: repeat(2, minmax(0, 1fr));
		gap: var(--space-6);
	}
	@media (max-width: 860px) {
		.cols {
			grid-template-columns: minmax(0, 1fr);
		}
	}
	.list {
		margin: 0;
		padding: 0;
		list-style: none;
		border-top: 1px solid var(--line);
	}
	.list li + li {
		border-top: 1px solid var(--line-faint);
	}
	.list a {
		display: flex;
		align-items: center;
		gap: var(--space-3);
		min-height: var(--control-lg);
		padding: var(--space-2) var(--space-1);
		color: var(--text-1);
		font-size: var(--text-sm);
		text-decoration: none;
		transition: background-color var(--dur-1) var(--ease-out);
	}
	.list a:hover {
		background: var(--surface-1);
	}
	.grow {
		flex: 1;
		min-width: 0;
	}
	.when {
		flex: none;
		font-size: var(--text-xs);
	}
	.ok-text {
		font-size: var(--text-xs);
	}
	.tight {
		gap: 0;
	}
	.code {
		color: var(--text-3);
		font-size: var(--text-xs);
	}
	.quick {
		display: flex;
		flex-wrap: wrap;
		gap: var(--space-2);
	}
	.checklist {
		display: flex;
		flex-direction: column;
		margin: 0;
		padding: 0;
		list-style: none;
		border: 1px solid var(--line);
		border-radius: var(--radius-lg);
		background: var(--surface-1);
	}
	.checklist li {
		display: flex;
		align-items: center;
		flex-wrap: wrap;
		gap: var(--space-3);
		padding: var(--space-3) var(--space-4);
	}
	.checklist li + li {
		border-top: 1px solid var(--line-faint);
	}
	.checklist .grow {
		display: flex;
		flex: 1 1 14rem;
		flex-direction: column;
		font-size: var(--text-sm);
	}
	.checklist strong {
		font-weight: var(--weight-medium);
	}
	.check {
		display: inline-grid;
		place-items: center;
		flex: none;
		width: 16px;
		height: 16px;
		border: 1px solid var(--line-hover);
		border-radius: var(--radius-full);
	}
	.done .check {
		border-color: var(--text-3);
		color: var(--text-2);
	}
	.done strong {
		color: var(--text-3);
	}
</style>

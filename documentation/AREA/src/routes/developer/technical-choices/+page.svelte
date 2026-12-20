<svelte:head>
  <title>Technical choices - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="technical-choices">Technical choices</h1>
<p>Each layer was scored on the same kinds of criteria: the layer’s own requirements (accessibility, security, contract, background work, integrity…), plus <strong>maintainability / handover</strong>, <strong>libraries for our tasks</strong>, <strong>alive / support policy</strong> and the <strong>team factor</strong>. Scores are backed by cited public benchmarks and by measurements we ran ourselves (2026-12-01). Details, weights and sources are in each document.</p>
<table>
<thead>
<tr>
<th>Layer</th>
<th>Choice</th>
<th>Compared with</th>
<th>Score (choice vs runner-up, /5)</th>
<th>Why in one line</th>
<th>Document</th>
</tr>
</thead>
<tbody>
<tr>
<td>Web front-end</td>
<td>Svelte 5 + Vite (TypeScript)</td>
<td>React, Vue</td>
<td>4.35 vs 3.95</td>
<td>Accessibility warnings at build time, code closest to HTML, smallest bundle (16 kB gzip measured), one member knows it</td>
<td><a href="/developer/frontend">tech/frontend.md</a></td>
</tr>
<tr>
<td>Back-end</td>
<td>ASP.NET Core 10 LTS (C#, minimal APIs)</td>
<td>TypeScript/Fastify, Go</td>
<td>4.70 vs 3.65</td>
<td>Security, background jobs and OpenAPI built in, supported to 2028-11, server owner knows C#</td>
<td><a href="/developer/backend">tech/backend.md</a></td>
</tr>
<tr>
<td>Persistence</td>
<td>PostgreSQL 19</td>
<td>SQLite, MongoDB</td>
<td>4.95 vs 4.05</td>
<td>Unique constraints dedup hook events even with 8 concurrent writers (measured), <code>jsonb</code> for node settings, everyone knows SQL</td>
<td><a href="/developer/persistence">tech/persistence.md</a></td>
</tr>
<tr>
<td>Mobile (Android)</td>
<td>Flutter</td>
<td>Kotlin + Compose, React Native, .NET MAUI, Capacitor</td>
<td>4.45 vs 4.30</td>
<td>Simplest entry for a team that has never built mobile: one codebase, hot reload, Dart close to C#; Compose is the fallback</td>
<td><a href="/developer/mobile">tech/mobile.md</a></td>
</tr>
</tbody>
</table>
<p>Evidence: the Svelte exploration in <a
  href="https://github.com/Yoyott29/Area/tree/main/explorations/web"
>explorations/web</a>, and the full demo in <code>explorations/</code> (ASP.NET Core API + PostgreSQL + Svelte + Flutter, one button each, started with Docker Compose). Local benchmarks (bundle sizes, server startup and memory, concurrent dedup) are described with their method in each document so they can be rerun; the scripts are in <a
  href="https://github.com/Yoyott29/Area/tree/main/explorations/benchmarks"
>explorations/benchmarks</a>.</p>
<h2 id="accessibility">Accessibility</h2>
<ul>
<li><strong>Target:</strong> WCAG 2.1 AA on web and mobile, with an audit report before the final delivery.</li>
<li><strong>Builder as a wizard, not a canvas:</strong> three steps (When, Only if, Then) made of form fields, usable with keyboard and screen reader. A drag-and-drop canvas is much harder to make accessible.</li>
<li><strong>Contrast</strong> at least 4.5:1, touch targets at least 44 px, visible focus, logical tab order.</li>
<li><strong>Never color alone:</strong> every status (succeeded, failed, pending) also has a text label.</li>
<li><strong>Translatable API errors</strong> (code + message), announced in French and English.</li>
<li><strong>Tests in CI:</strong> on mobile, <code>flutter test</code> asserts contrast, tap target size and labels. On web, CI runs eslint, <code>svelte-check</code> and the unit tests, but no accessibility audit yet.</li>
<li><strong>Checked by hand:</strong> keyboard navigation and NVDA on web, TalkBack on mobile. axe-core and Lighthouse on web are planned (<a href="https://github.com/Yoyott29/Area/issues/42" rel="nofollow">#42</a>, <a href="https://github.com/Yoyott29/Area/issues/57" rel="nofollow">#57</a>) and not in CI today.</li>
</ul>
</article>

<svelte:head>
  <title>Web front end - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="web-front-end">Web front-end</h1>
<p><strong>Decision: SvelteKit + Svelte 5 + Vite (JavaScript).</strong> Runner-up: Vue 3 (tied with React on score, closer to Svelte’s model). The initial scaffold uses JavaScript as requested by the web client owner.</p>
<h2
  id="1-scope-what-the-web-client-must-do-in-area"
>1. Scope: what the web client must do in AREA</h2>
<p>The web client is the only place where a user builds workflows. It must:</p>
<ul>
<li>register, confirm the account and log in (password or OpenID Connect);</li>
<li>connect third-party services through OAuth2 (redirect flows started by the server);</li>
<li>build a workflow in the <strong>builder</strong>: one trigger, an optional condition, one or more reactions, with data references like <code>&#123;&#123; trigger.subject &#125;&#125;</code> (requirements “Workflows”, “Data between nodes”);</li>
<li>list automations, enable or disable them, show execution history;</li>
<li>read the service catalogue from the server (<code>about.json</code>) instead of hard-coding it;</li>
<li>meet <strong>WCAG 2.1 AA</strong>, with an audit report (requirement “Clients & Server”);</li>
<li>work in <strong>two languages</strong> (French and English) on the whole main flow;</li>
<li>call the server only through the <strong>OpenAPI</strong> contract.</li>
</ul>
<p>The current client lives in <code>src/web-client/</code> as a SvelteKit application using Svelte 5, JavaScript, Vite, and Paraglide. It has a home page that loads the catalogue (<code>/about.json</code>), register and login pages, a workflow builder (<code>/builder</code>: When / Only if / Then, built from the parameter schemas of <code>/about.json</code>) and an automations page (<code>/automations</code>: switch on or off, run history). Reusable components live in <code>src/lib/components/</code>, API calls in <code>src/lib/api/</code>, and French/English messages in <code>messages/</code>. The access token is kept in memory only, so reloading the page signs the user out.</p>
<p>The architecture decision is to keep business rules in the ASP.NET Core server (<a
  href="/developer/backend"
>backend.md</a>) and to keep the web client a thin client of the API. It is built with SvelteKit's <code>adapter-node</code> and served by Node.js on port 8081 in Docker Compose (<code>src/web-client/Dockerfile</code>); Paraglide's server middleware handles the locale. SvelteKit server routes must not contain product business logic.</p>
<h2 id="2-criteria">2. Criteria</h2>
<p>Criteria C1 to C4 come from the first version of this document. C5 to C8 were added after review. C9 (performance) is kept low on purpose.</p>
<table>
<thead>
<tr>
<th>#</th>
<th>Criterion</th>
<th>Weight</th>
<th>Why it matters for us</th>
</tr>
</thead>
<tbody>
<tr>
<td>C1</td>
<td>Accessibility tooling</td>
<td>20 %</td>
<td>WCAG AA is mandatory on both clients and an audit report is graded. The builder is the hardest screen.</td>
</tr>
<tr>
<td>C2</td>
<td>Security</td>
<td>10 %</td>
<td>We display user content (workflow names, mail subjects): XSS must be hard to write. Every npm package is supply-chain risk (SEC-DEPS).</td>
</tr>
<tr>
<td>C3</td>
<td>Learning curve</td>
<td>10 %</td>
<td>MVP in 3 weeks. The web owner must be productive in week 1.</td>
</tr>
<tr>
<td>C4</td>
<td>OpenAPI client generation</td>
<td>5 %</td>
<td>The OpenAPI file is the contract. Low weight because generators are framework-agnostic: it does not separate the options.</td>
</tr>
<tr>
<td>C5</td>
<td><strong>Maintainability / handover</strong></td>
<td>15 %</td>
<td>The requirement is that the product “can be handed to someone else”. Typing, conventions, readable code, good docs, size of the hiring pool.</td>
</tr>
<tr>
<td>C6</td>
<td><strong>Libraries for our tasks</strong></td>
<td>15 %</td>
<td>i18n, forms, routing, accessible widgets, a11y testing: we want to glue, not rewrite.</td>
</tr>
<tr>
<td>C7</td>
<td><strong>Alive / recent updates</strong></td>
<td>10 %</td>
<td>No forgotten stack: recent releases, active maintainers, a clear support story.</td>
</tr>
<tr>
<td>C8</td>
<td><strong>Team factor</strong></td>
<td>10 %</td>
<td>What the team already knows reduces risk in a 3-week MVP. See section 9.</td>
</tr>
<tr>
<td>C9</td>
<td>Performance and bundle size</td>
<td>5 %</td>
<td>Our pages are forms and lists. Any modern framework is fast enough, so this only breaks ties.</td>
</tr>
</tbody>
</table>
<p><strong>How weights were chosen:</strong> criteria that are graded or mandatory (accessibility, handover) get the most weight. Criteria that do not separate the options (OpenAPI generation) or that barely affect our product (raw speed) get 5 %. Team factor is 10 %, not more, so that a good technical choice can still beat a familiar one.</p>
<h2 id="3-options-considered">3. Options considered</h2>
<ul>
<li><strong>Svelte 5 + Vite.</strong> A compiler: components are <code>.svelte</code> files close to plain HTML, CSS and JS. Reactivity uses a few “runes” (<code>$state</code>, <code>$derived</code>, <code>$effect</code>, <code>$props</code>). The compiler emits accessibility warnings at build time.</li>
<li><strong>React 19 + Vite.</strong> The most used UI library. Components in JSX, state with hooks. Huge ecosystem, including the best headless accessible components (React Aria). No built-in conventions: routing, forms and data loading are separate choices.</li>
<li><strong>Vue 3 + Vite.</strong> Single-file components with HTML-like templates, official router and state library. Gentle learning curve, solid docs, medium ecosystem.</li>
</ul>
<p>Not kept: Angular (heavier, more concepts for a 3-week MVP; 33.8 kB gzip in the benchmark below vs 9.7 kB for Svelte), and full-stack frameworks used with server code (Next.js, Nuxt, SvelteKit with server routes), which the requirements discourage.</p>
<h2 id="4-comparison">4. Comparison</h2>
<p>Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.</p>
<table>
<thead>
<tr>
<th>Option</th>
<th>C1 A11y (20)</th>
<th>C2 Security (10)</th>
<th>C3 Learning (10)</th>
<th>C4 OpenAPI (5)</th>
<th>C5 Handover (15)</th>
<th>C6 Libraries (15)</th>
<th>C7 Alive (10)</th>
<th>C8 Team (10)</th>
<th>C9 Perf (5)</th>
<th><strong>Total</strong></th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Svelte 5</strong></td>
<td><strong>5</strong>: compiler a11y warnings at build time (we measured them, see 5.3) + lint + axe</td>
<td>4: text escaped by default, <code>&#123;@html&#125;</code> is the only raw path and is lintable</td>
<td><strong>5</strong>: closest to HTML, small API</td>
<td>5</td>
<td>3: readable JavaScript and Svelte diagnostics; smaller hiring pool</td>
<td>3: fewer libraries; i18n, forms and headless widgets exist but with fewer choices</td>
<td>5: 81 releases in 12 months</td>
<td><strong>4</strong>: one member has used Svelte</td>
<td><strong>5</strong>: smallest bundle</td>
<td><strong>4.20</strong></td>
</tr>
<tr>
<td>React 19</td>
<td>4: best component library (React Aria), but checks are lint-only</td>
<td>4: escaped by default, <code>dangerouslySetInnerHTML</code> explicit</td>
<td>3: JSX, hooks rules, effect pitfalls</td>
<td>5</td>
<td>4: largest hiring pool; no imposed structure</td>
<td><strong>5</strong>: largest ecosystem</td>
<td>5</td>
<td>2: no experience in the team</td>
<td>3: 4x Svelte’s bundle</td>
<td>3.95</td>
</tr>
<tr>
<td>Vue 3</td>
<td>4: <code>eslint-plugin-vuejs-accessibility</code> + axe</td>
<td>4: escaped by default, <code>v-html</code> explicit and lintable</td>
<td>4: templates close to HTML</td>
<td>5</td>
<td>4: official router/store give conventions; good docs</td>
<td>4: medium ecosystem</td>
<td>5</td>
<td>2: no experience in the team</td>
<td>4</td>
<td>3.95</td>
</tr>
</tbody>
</table>
<p><strong>Reading the result.</strong> Svelte wins on the two things that are graded most (accessibility, readability) and on team experience. React wins on libraries. If we remove the team factor completely, Svelte still leads (4.22 vs 4.17 for React and Vue), so the choice does not rest only on familiarity.</p>
<h2 id="5-benchmarks">5. Benchmarks</h2>
<h3
  id="51-cited-js-framework-benchmark-krausest-chrome-158-run"
>5.1 Cited: js-framework-benchmark (krausest), Chrome 158 run</h3>
<p>Source: data file of release <code>chrome158</code> (published 2026-11-22). The project runs the same table app (create, update, swap, remove rows) in every framework. “Slowdown” is the geometric mean, over the 9 CPU tests, of each framework’s median time divided by the fastest of the 213 keyed implementations. We computed it from the published raw data without weights, so it can differ slightly from the weighted value on the website.</p>
<table>
<thead>
<tr>
<th>Implementation (version)</th>
<th>CPU slowdown (1.00 = fastest)</th>
<th>Swap rows (ms)</th>
<th>Create 10k rows (ms)</th>
<th>Memory when ready (MB)</th>
<th>Compressed size (kB)</th>
<th>First paint (ms)</th>
</tr>
</thead>
<tbody>
<tr>
<td>vanilla JS (reference)</td>
<td>1.03</td>
<td>10.9</td>
<td>205.4</td>
<td>0.56</td>
<td>2.5</td>
<td>49.5</td>
</tr>
<tr>
<td><strong>Svelte 5.42.1</strong></td>
<td><strong>1.24</strong></td>
<td>12.8</td>
<td>223.3</td>
<td>0.67</td>
<td><strong>9.7</strong></td>
<td>61.8</td>
</tr>
<tr>
<td>Vue 3.5.39</td>
<td>1.31</td>
<td>13.0</td>
<td>241.7</td>
<td>0.87</td>
<td>23.3</td>
<td>94.8</td>
</tr>
<tr>
<td>Vue Vapor 3.6.0-rc.5 (preview)</td>
<td>1.12</td>
<td>12.6</td>
<td>222.2</td>
<td>0.76</td>
<td>18.7</td>
<td>85.1</td>
</tr>
<tr>
<td>React 19.2.0 (hooks)</td>
<td>1.86</td>
<td>87.4</td>
<td>341.6</td>
<td>1.18</td>
<td>51.4</td>
<td>228.9</td>
</tr>
<tr>
<td>Angular 22.2.2 (signals, no zone)</td>
<td>1.68</td>
<td>25.0</td>
<td>285.7</td>
<td>1.14</td>
<td>33.8</td>
<td>127.6</td>
</tr>
</tbody>
</table>
<p>What this means for us: Svelte ships about 5x less JavaScript than React and paints first about 3.7x sooner on this test. This helps users on slow phones and networks, but our screens are small, so it is a tie-breaker only (weight 5 %).</p>
<h3
  id="52-measured-by-us-default-vite-templates"
>5.2 Measured by us: default Vite templates</h3>
<p>Machine: Intel i7-11800H (16 threads), 15 GB RAM, Debian 13, Node 22.23.4, npm 10.9.9, <code>create-vite</code> 9.4.0, Vite 8.4.0. Date: 2026-12-01.
Method: <code>npx create-vite@9.4.0 &lt;name&gt; --template &lt;svelte-ts|react-ts|vue-ts|vanilla-ts&gt;</code>, <code>npm install</code>, one warm-up build, then <code>vite build</code> 5 times; size is the output JS file, gzip with <code>gzip -9</code>.</p>
<table>
<thead>
<tr>
<th>Template</th>
<th>Framework version</th>
<th>JS raw (kB)</th>
<th>JS gzip (kB)</th>
<th>Build time, median of 5 (s)</th>
<th>Installed packages</th>
<th><code>node_modules</code></th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>svelte-ts</strong></td>
<td>Svelte 5.59</td>
<td>41.3</td>
<td><strong>16.0</strong></td>
<td>0.67</td>
<td>49</td>
<td>78 MB</td>
</tr>
<tr>
<td>vue-ts</td>
<td>Vue 3.5.46</td>
<td>66.6</td>
<td>25.7</td>
<td>0.50</td>
<td>54</td>
<td>84 MB</td>
</tr>
<tr>
<td>react-ts</td>
<td>React 19.3.1</td>
<td>221.9</td>
<td>68.3</td>
<td>0.41</td>
<td>29</td>
<td>98 MB</td>
</tr>
<tr>
<td>vanilla-ts (no framework)</td>
<td>none</td>
<td>4.5</td>
<td>2.0</td>
<td>0.33</td>
<td>18</td>
<td>67 MB</td>
</tr>
</tbody>
</table>
<p>Notes, to be honest about the limits:</p>
<ul>
<li>The three templates are small counter demos, not the same app. They show the fixed cost of each framework, which is what a small app like ours mostly pays.</li>
<li>Svelte builds slowest (the compiler does more work, including a11y checks), but all builds take under one second.</li>
<li>Svelte’s template installs more packages than React’s, because it includes <code>svelte-check</code> and its checker tooling. At <strong>runtime</strong>, each app depends on its framework only. The old claim “smaller dependency tree” is therefore true for the shipped code, not for the dev tooling.</li>
</ul>
<h3
  id="53-measured-by-us-our-own-exploration"
>5.3 Measured by us: our own exploration</h3>
<ul>
<li><a
  href="https://github.com/Yoyott29/Area/tree/main/explorations/web"
>explorations/web</a> (Svelte 5.59.2, Vite 7.3.8): pages, a shared <code>Button</code>, <code>ServiceCard</code>, and a demo that calls the server. Production build in 0.94 s: 44.7 kB JS (17.2 kB gzip) and 0.8 kB CSS. No compiler warning.</li>
<li>Accessibility check: a snippet with a missing <code>alt</code>, an unlabelled input, <code>role="banana"</code> and <code>href="#"</code> produced <strong>3 accessibility warnings from the Svelte compiler</strong> during the build, with no plugin installed.</li>
<li>The full stack demo (server + web + database, and mobile once ready) lives in <code>explorations/</code> (server+web+db+mobile demo).</li>
</ul>
<h3
  id="54-cited-popularity-and-satisfaction-stack-overflow-developer-survey-2026"
>5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)</h3>
<table>
<thead>
<tr>
<th>Framework</th>
<th>Used by (% of respondents)</th>
<th>Admired (% who used it and want to keep using it)</th>
</tr>
</thead>
<tbody>
<tr>
<td>Svelte</td>
<td>7.8 %</td>
<td><strong>59.4 %</strong></td>
</tr>
<tr>
<td>Vue.js</td>
<td>17.2 %</td>
<td>47.2 %</td>
</tr>
<tr>
<td>React</td>
<td><strong>41.5 %</strong></td>
<td>46.7 %</td>
</tr>
<tr>
<td>Angular</td>
<td>16.0 %</td>
<td>42.1 %</td>
</tr>
</tbody>
</table>
<p>Svelte has the most satisfied users of the four; React has by far the most users (more people can take over a React codebase).</p>
<h2
  id="6-libraries-we-will-use-for-our-tasks"
>6. Libraries we will use for our tasks</h2>
<p>All versions and dates checked on npm on 2026-12-01. Downloads are for the week 2026-11-23 to 2026-11-29.</p>
<table>
<thead>
<tr>
<th>Our task</th>
<th>Package (latest)</th>
<th>Last release</th>
<th>Weekly downloads</th>
<th>Maturity / note</th>
</tr>
</thead>
<tbody>
<tr>
<td>Build and dev server</td>
<td><code>vite</code> 8.4.0</td>
<td>2026-11-26</td>
<td>268 M</td>
<td>Industry standard</td>
</tr>
<tr>
<td>Routing (target: static SPA, no server business logic)</td>
<td><code>@sveltejs/kit</code> 3.4.1 with <code>@sveltejs/adapter-static</code> 4.0.1 and <code>ssr = false</code></td>
<td>2026-11-25</td>
<td>4.5 M</td>
<td>Official. Static deployment is the target; the current scaffold still uses <code>adapter-auto</code>. No business <code>+server</code> files or form actions. Alternative: <code>svelte-spa-router</code> 5.1.1 (52 k/week, one maintainer)</td>
</tr>
<tr>
<td>API client from OpenAPI</td>
<td><code>openapi-fetch</code> 0.17.0 (candidate)</td>
<td>2026-02-11</td>
<td>17.5 M</td>
<td>JavaScript-compatible fetch wrapper; not adopted: the client calls the API with small <code>fetch</code> modules in <code>src/lib/api/</code></td>
</tr>
<tr>
<td>(alternative)</td>
<td>Native Fetch API</td>
<td>Built in</td>
<td>—</td>
<td>No dependency; add shared request and error handling when API integration starts</td>
</tr>
<tr>
<td>Server data cache</td>
<td><code>@tanstack/svelte-query</code> 6.4.7</td>
<td>2026-11-23</td>
<td>0.46 M</td>
<td>Same library as the React version (84 M/week)</td>
</tr>
<tr>
<td>Translations FR/EN</td>
<td><code>@inlang/paraglide-js</code> 3.2.2</td>
<td>2026-11-10</td>
<td>1.3 M</td>
<td>Typed messages, unused ones removed from the bundle. We avoid <code>svelte-i18n</code> (last release 2024-10-21)</td>
</tr>
<tr>
<td>Forms and validation</td>
<td><code>zod</code> 4.6.7, <code>sveltekit-superforms</code> 3.1.0, <code>formsnap</code> 2.1.0</td>
<td>2026-10</td>
<td>434 M / 0.33 M / 0.18 M</td>
<td><code>formsnap</code> wires labels, descriptions and error messages with ARIA for us</td>
</tr>
<tr>
<td>Accessible widgets (dialog, menu, select)</td>
<td><code>bits-ui</code> 2.22.0</td>
<td>2026-11-21</td>
<td>1.7 M</td>
<td>Headless components following WAI-ARIA patterns</td>
</tr>
<tr>
<td>A11y at build time</td>
<td>Svelte compiler (built in), <code>eslint-plugin-svelte</code> 3.24.1, <code>svelte-check</code> 4.7.9</td>
<td>2026-11</td>
<td>2.3 M / 4.8 M</td>
<td>Rule <code>svelte/no-at-html-tags</code> blocks raw HTML (XSS)</td>
</tr>
<tr>
<td>A11y in CI</td>
<td><code>axe-core</code> 4.14.1 via <code>@axe-core/playwright</code> 4.14.1, Lighthouse CI</td>
<td>2026-11-24</td>
<td>110 M / 26 M</td>
<td>Planned, not in CI yet (<a href="https://github.com/Yoyott29/Area/issues/42" rel="nofollow">#42</a>, <a href="https://github.com/Yoyott29/Area/issues/57" rel="nofollow">#57</a>); see <a href="/developer/technical-choices">choix-techniques.md</a></td>
</tr>
<tr>
<td>Unit and end-to-end tests</td>
<td><code>vitest</code> 5.1.2, <code>@playwright/test</code> 1.65.1</td>
<td>2026-11</td>
<td>178 M / 131 M</td>
<td>Standard</td>
</tr>
<tr>
<td>Dependency scan (SEC-DEPS)</td>
<td><code>npm audit</code> + Dependabot</td>
<td>built in</td>
<td>n/a</td>
<td>Blocks the PR on high severity</td>
</tr>
</tbody>
</table>
<p>For comparison, the React equivalents are richer (<code>react-aria-components</code> 1.22.1, <code>react-hook-form</code> 7.92.0 with 60 M/week, <code>react-i18next</code> 18.0.3 with 26 M/week). Vue has <code>vue-i18n</code> 11.4.24 and <code>reka-ui</code> 2.12.0, but <code>vee-validate</code> was last released on 2025-06-07. This is why Svelte gets 3 on C6 and React 5.</p>
<h2 id="7-maintenance-and-handover">7. Maintenance and handover</h2>
<p>What a new developer needs to continue the web client:</p>
<ul>
<li><strong>Setup:</strong> Node LTS, <code>npm ci</code>, <code>npm run dev</code>. The whole stack also starts with Docker Compose.</li>
<li><strong>Language:</strong> JavaScript in <code>.js</code> files and Svelte components, with <code>svelte-check</code> for Svelte diagnostics. Add API contract tests when the client is connected to OpenAPI.</li>
<li><strong>Structure:</strong> SvelteKit’s file-based routing (<code>src/routes/...</code>) is a convention a newcomer can follow without asking. Shared components go in <code>src/lib/components</code>.</li>
<li><strong>Readability:</strong> a <code>.svelte</code> file is HTML with a <code>&lt;script&gt;</code> and a <code>&lt;style&gt;</code> block. Reactivity is 4 runes. Someone who knows HTML and a bit of JS can read it on day one.</li>
<li><strong>Docs:</strong> the official docs and tutorial at svelte.dev are complete and versioned.</li>
<li><strong>Known trap:</strong> many answers online (and AI assistants) still show Svelte 4 syntax (<code>$:</code>, <code>export let</code>). Our <code>HOWTOCONTRIBUTE.md</code> must say “Svelte 5 runes only”, and the linter flags the old syntax.</li>
<li><strong>Hiring pool:</strong> smaller than React (7.8 % vs 41.5 % of developers). The low learning curve makes this acceptable: a React or Vue developer can read our code quickly.</li>
</ul>
<h2 id="8-ecosystem-health">8. Ecosystem health</h2>
<p>Checked 2026-12-01 on npm and GitHub.</p>
<table>
<thead>
<tr>
<th></th>
<th>Svelte</th>
<th>React</th>
<th>Vue</th>
</tr>
</thead>
<tbody>
<tr>
<td>Latest stable</td>
<td>5.59.2 (2026-11-25)</td>
<td>19.3.1 (2026-10-14)</td>
<td>3.5.46 (2026-11-20)</td>
</tr>
<tr>
<td>Current major since</td>
<td>5.0.0, 2024-10-19</td>
<td>19.0.0, 2024-12-05</td>
<td>3.0.0, 2020-09-18 (3.5.0: 2024-09-03)</td>
</tr>
<tr>
<td>Stable releases, last 12 months</td>
<td>81</td>
<td>29</td>
<td>21</td>
</tr>
<tr>
<td>npm downloads per week</td>
<td>9.8 M</td>
<td>252 M</td>
<td>25.5 M</td>
</tr>
<tr>
<td>GitHub stars / contributors</td>
<td>90.1 k / 1,000+</td>
<td>253 k / 2,000+</td>
<td>55.2 k / 675</td>
</tr>
<tr>
<td>Backing</td>
<td>Core maintainers paid by Vercel, plus community</td>
<td>React Foundation (Meta-originated)</td>
<td>Independent team, sponsors</td>
</tr>
<tr>
<td>Support policy</td>
<td>Latest major only, no LTS</td>
<td>Latest major only, no LTS</td>
<td>Latest major only, no LTS (Vue 2 ended 2023-12-31)</td>
</tr>
</tbody>
</table>
<p>None of the three has an LTS line, so we pin versions in the lockfile and let Dependabot propose updates. Svelte releases very often (small patch releases), which is a sign of activity, but it means we must read changelogs before upgrading.</p>
<h2 id="9-team-factor">9. Team factor</h2>
<ul>
<li><strong>One team member has already built with Svelte.</strong> That member can set up the skeleton (task W1), write the conventions, and review the other members’ web code from day one.</li>
<li>No one in the team has shipped a React or Vue project. With React, the web owner would learn JSX, hooks rules and the effect model during a 3-week MVP.</li>
<li>Svelte templates are close to the HTML/CSS everyone knows, so the server and mobile members can fix a web bug without training.</li>
<li>Honest limit: if the Svelte-experienced member is unavailable, the others still start from the official tutorial. We accept this because the learning curve is the lowest of the three (C3).</li>
</ul>
<h2 id="10-decision">10. Decision</h2>
<p><strong>SvelteKit + Svelte 5 + Vite, in JavaScript, targeted for static single-page deployment.</strong> The initial implementation is in <code>src/web-client/</code>, with shared components and Paraglide FR/EN messages. Svelte gives accessibility feedback at build time, which matters because WCAG AA is graded and the builder is complex. Its code is the closest to plain HTML, so it is the easiest to hand over. It ships the least JavaScript (16.0 kB gzip measured, 9.7 kB in the krausest app). One member already knows it.</p>
<p><strong>Fallback: Vue 3.</strong> Its single-file components and templates are the closest model to Svelte, so components and tests could be ported. We would switch if a library we need (for example an accessible component) is missing in Svelte and too costly to write.</p>
<h2 id="11-risks-and-mitigations">11. Risks and mitigations</h2>
<table>
<thead>
<tr>
<th>Risk</th>
<th>Mitigation</th>
</tr>
</thead>
<tbody>
<tr>
<td>Smaller ecosystem: a library we need does not exist</td>
<td>Prefer framework-agnostic libraries (zod, openapi-fetch, axe-core); <code>bits-ui</code> covers the common accessible widgets; fallback Vue 3</td>
</tr>
<tr>
<td>Online answers and AI assistants use Svelte 4 syntax</td>
<td>“Runes only” rule in <code>HOWTOCONTRIBUTE.md</code>, lint in CI</td>
</tr>
<tr>
<td>Using SvelteKit drifts into a full-stack app (server routes)</td>
<td>Target: <code>adapter-static</code> + <code>ssr = false</code>; the scaffold still has <code>adapter-auto</code>. Reject business <code>+server</code> or <code>+page.server</code> files in review, and configure static deployment before release.</td>
</tr>
<tr>
<td>Very fast release cadence breaks something</td>
<td>Lockfile, Dependabot PRs, CI must pass before merge</td>
</tr>
<tr>
<td>Raw HTML injection (XSS)</td>
<td>Lint rule <code>svelte/no-at-html-tags</code>; strict Content-Security-Policy in the web container</td>
</tr>
<tr>
<td>The builder becomes too complex to keep accessible</td>
<td>Wizard of form steps (When / Only if / Then), not a canvas; axe and keyboard checks on every PR</td>
</tr>
</tbody>
</table>
<h2 id="12-sources">12. Sources</h2>
<ul>
<li>js-framework-benchmark, release chrome158: <a
  href="https://github.com/krausest/js-framework-benchmark/releases/tag/chrome158"
  rel="nofollow"
>https://github.com/krausest/js-framework-benchmark/releases/tag/chrome158</a> (raw data: <a
  href="https://github.com/krausest/js-framework-benchmark/blob/chrome158/webdriver-ts-results/src/results.ts"
  rel="nofollow"
>https://github.com/krausest/js-framework-benchmark/blob/chrome158/webdriver-ts-results/src/results.ts</a>, results page: <a
  href="https://krausest.github.io/js-framework-benchmark/current.html"
  rel="nofollow"
>https://krausest.github.io/js-framework-benchmark/current.html</a>)</li>
<li>Stack Overflow Developer Survey 2026, technology data: <a
  href="https://survey.stackoverflow.co/2026/technology/data"
  rel="nofollow"
>https://survey.stackoverflow.co/2026/technology/data</a></li>
<li>Svelte compiler warnings (a11y): <a
  href="https://svelte.dev/docs/svelte/compiler-warnings"
  rel="nofollow"
>https://svelte.dev/docs/svelte/compiler-warnings</a></li>
<li>SvelteKit single-page apps: <a
  href="https://svelte.dev/docs/kit/single-page-apps"
  rel="nofollow"
>https://svelte.dev/docs/kit/single-page-apps</a></li>
<li>eslint-plugin-svelte <code>no-at-html-tags</code>: <a
  href="https://sveltejs.github.io/eslint-plugin-svelte/rules/no-at-html-tags/"
  rel="nofollow"
>https://sveltejs.github.io/eslint-plugin-svelte/rules/no-at-html-tags/</a></li>
<li>Paraglide JS: <a
  href="https://inlang.com/m/gerre34r/library-inlang-paraglideJs"
  rel="nofollow"
>https://inlang.com/m/gerre34r/library-inlang-paraglideJs</a></li>
<li>openapi-typescript / openapi-fetch: <a
  href="https://openapi-ts.dev"
  rel="nofollow"
>https://openapi-ts.dev</a></li>
<li>bits-ui: <a href="https://bits-ui.com" rel="nofollow">https://bits-ui.com</a></li>
<li>axe-core: <a
  href="https://github.com/dequelabs/axe-core"
  rel="nofollow"
>https://github.com/dequelabs/axe-core</a></li>
<li>npm registry and download API (versions, dates, weekly downloads): <a
  href="https://www.npmjs.com"
  rel="nofollow"
>https://www.npmjs.com</a> and <a
  href="https://api.npmjs.org/downloads/point/last-week/svelte"
  rel="nofollow"
>https://api.npmjs.org/downloads/point/last-week/svelte</a> (same URL pattern for each package)</li>
<li>GitHub repositories (stars, contributors): <a
  href="https://github.com/sveltejs/svelte"
  rel="nofollow"
>https://github.com/sveltejs/svelte</a>, <a
  href="https://github.com/facebook/react"
  rel="nofollow"
>https://github.com/facebook/react</a>, <a
  href="https://github.com/vuejs/core"
  rel="nofollow"
>https://github.com/vuejs/core</a></li>
<li>Vite: <a href="https://vite.dev" rel="nofollow">https://vite.dev</a></li>
</ul>
</article>

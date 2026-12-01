# Web front-end

**Decision: Svelte 5 + Vite (TypeScript).** Runner-up: Vue 3 (tied with React on score, closer to Svelte's model). Last reviewed: 2026-12-01.

## 1. Scope: what the web client must do in AREA

The web client is the only place where a user builds workflows. It must:

- register, confirm the account and log in (password or OpenID Connect);
- connect third-party services through OAuth2 (redirect flows started by the server);
- build a workflow in the **builder**: one trigger, an optional condition, one or more reactions, with data references like `{{ trigger.subject }}` (subject: "Workflows", "Data between nodes");
- list automations, enable or disable them, show execution history;
- read the service catalogue from the server (`about.json`) instead of hard-coding it;
- meet **WCAG 2.1 AA**, with an audit report (subject: "Clients & Server");
- work in **two languages** (French and English) on the whole main flow;
- call the server only through the **OpenAPI** contract.

The subject strongly discourages full-stack frameworks, so the web client is a static single-page app that talks to the ASP.NET Core server ([backend.md](backend.md)). It owns no business rule.

## 2. Criteria

Criteria C1 to C4 come from the first version of this document. C5 to C8 were added after review. C9 (performance) is kept low on purpose.

| # | Criterion | Weight | Why it matters for us |
| --- | --- | --- | --- |
| C1 | Accessibility tooling | 20 % | WCAG AA is mandatory on both clients and an audit report is graded. The builder is the hardest screen. |
| C2 | Security | 10 % | We display user content (workflow names, mail subjects): XSS must be hard to write. Every npm package is supply-chain risk (SEC-DEPS). |
| C3 | Learning curve | 10 % | MVP in 3 weeks. The web owner must be productive in week 1. |
| C4 | OpenAPI client generation | 5 % | The OpenAPI file is the contract. Low weight because generators are framework-agnostic: it does not separate the options. |
| C5 | **Maintainability / handover** | 15 % | The subject says the product "can be handed to someone else". Typing, conventions, readable code, good docs, size of the hiring pool. |
| C6 | **Libraries for our tasks** | 15 % | i18n, forms, routing, accessible widgets, a11y testing: we want to glue, not rewrite. |
| C7 | **Alive / recent updates** | 10 % | No forgotten stack: recent releases, active maintainers, a clear support story. |
| C8 | **Team factor** | 10 % | What the team already knows reduces risk in a 3-week MVP. See section 9. |
| C9 | Performance and bundle size | 5 % | Our pages are forms and lists. Any modern framework is fast enough, so this only breaks ties. |

**How weights were chosen:** criteria that are graded or mandatory in the subject (accessibility, handover) get the most weight. Criteria that do not separate the options (OpenAPI generation) or that barely affect our product (raw speed) get 5 %. Team factor is 10 %, not more, so that a good technical choice can still beat a familiar one.

## 3. Options considered

- **Svelte 5 + Vite.** A compiler: components are `.svelte` files close to plain HTML, CSS and JS. Reactivity uses a few "runes" (`$state`, `$derived`, `$effect`, `$props`). The compiler emits accessibility warnings at build time.
- **React 19 + Vite.** The most used UI library. Components in JSX, state with hooks. Huge ecosystem, including the best headless accessible components (React Aria). No built-in conventions: routing, forms and data loading are separate choices.
- **Vue 3 + Vite.** Single-file components with HTML-like templates, official router and state library. Gentle learning curve, solid docs, medium ecosystem.

Not kept: Angular (heavier, more concepts for a 3-week MVP; 33.8 kB gzip in the benchmark below vs 9.7 kB for Svelte), and full-stack frameworks used with server code (Next.js, Nuxt, SvelteKit with server routes), which the subject discourages.

## 4. Comparison

Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.

| Option | C1 A11y (20) | C2 Security (10) | C3 Learning (10) | C4 OpenAPI (5) | C5 Handover (15) | C6 Libraries (15) | C7 Alive (10) | C8 Team (10) | C9 Perf (5) | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Svelte 5** | **5**: compiler a11y warnings at build time (we measured them, see 5.3) + lint + axe | 4: text escaped by default, `{@html}` is the only raw path and is lintable | **5**: closest to HTML, small API | 5 | 4: typed with `svelte-check`, readable files; smaller hiring pool | 3: fewer libraries; i18n, forms and headless widgets exist but with fewer choices | 5: 81 releases in 12 months | **4**: one member has used Svelte | **5**: smallest bundle | **4.35** |
| React 19 | 4: best component library (React Aria), but checks are lint-only | 4: escaped by default, `dangerouslySetInnerHTML` explicit | 3: JSX, hooks rules, effect pitfalls | 5 | 4: largest hiring pool; no imposed structure | **5**: largest ecosystem | 5 | 2: no experience in the team | 3: 4x Svelte's bundle | 3.95 |
| Vue 3 | 4: `eslint-plugin-vuejs-accessibility` + axe | 4: escaped by default, `v-html` explicit and lintable | 4: templates close to HTML | 5 | 4: official router/store give conventions; good docs | 4: medium ecosystem | 5 | 2: no experience in the team | 4 | 3.95 |

**Reading the result.** Svelte wins on the two things the subject grades most (accessibility, readability) and on team experience. React wins on libraries. If we remove the team factor completely, Svelte still leads (4.39 vs 4.17 for React and Vue), so the choice does not rest only on familiarity.

## 5. Benchmarks

### 5.1 Cited: js-framework-benchmark (krausest), Chrome 158 run

Source: data file of release `chrome158` (published 2026-11-22). The project runs the same table app (create, update, swap, remove rows) in every framework. "Slowdown" is the geometric mean, over the 9 CPU tests, of each framework's median time divided by the fastest of the 213 keyed implementations. We computed it from the published raw data without weights, so it can differ slightly from the weighted value on the website.

| Implementation (version) | CPU slowdown (1.00 = fastest) | Swap rows (ms) | Create 10k rows (ms) | Memory when ready (MB) | Compressed size (kB) | First paint (ms) |
| --- | --- | --- | --- | --- | --- | --- |
| vanilla JS (reference) | 1.03 | 10.9 | 205.4 | 0.56 | 2.5 | 49.5 |
| **Svelte 5.42.1** | **1.24** | 12.8 | 223.3 | 0.67 | **9.7** | 61.8 |
| Vue 3.5.39 | 1.31 | 13.0 | 241.7 | 0.87 | 23.3 | 94.8 |
| Vue Vapor 3.6.0-rc.5 (preview) | 1.12 | 12.6 | 222.2 | 0.76 | 18.7 | 85.1 |
| React 19.2.0 (hooks) | 1.86 | 87.4 | 341.6 | 1.18 | 51.4 | 228.9 |
| Angular 22.2.2 (signals, no zone) | 1.68 | 25.0 | 285.7 | 1.14 | 33.8 | 127.6 |

What this means for us: Svelte ships about 5x less JavaScript than React and paints first about 3.7x sooner on this test. This helps users on slow phones and networks, but our screens are small, so it is a tie-breaker only (weight 5 %).

### 5.2 Measured by us: default Vite templates

Machine: Intel i7-11800H (16 threads), 15 GB RAM, Debian 13, Node 22.23.4, npm 10.9.9, `create-vite` 9.4.0, Vite 8.4.0. Date: 2026-12-01.
Method: `npx create-vite@9.4.0 <name> --template <svelte-ts|react-ts|vue-ts|vanilla-ts>`, `npm install`, one warm-up build, then `vite build` 5 times; size is the output JS file, gzip with `gzip -9`.

| Template | Framework version | JS raw (kB) | JS gzip (kB) | Build time, median of 5 (s) | Installed packages | `node_modules` |
| --- | --- | --- | --- | --- | --- | --- |
| **svelte-ts** | Svelte 5.59 | 41.3 | **16.0** | 0.67 | 49 | 78 MB |
| vue-ts | Vue 3.5.46 | 66.6 | 25.7 | 0.50 | 54 | 84 MB |
| react-ts | React 19.3.1 | 221.9 | 68.3 | 0.41 | 29 | 98 MB |
| vanilla-ts (no framework) | none | 4.5 | 2.0 | 0.33 | 18 | 67 MB |

Notes, to be honest about the limits:

- The three templates are small counter demos, not the same app. They show the fixed cost of each framework, which is what a small app like ours mostly pays.
- Svelte builds slowest (the compiler does more work, including a11y checks), but all builds take under one second.
- Svelte's template installs more packages than React's, because it includes `svelte-check` and TypeScript tooling. At **runtime**, each app depends on its framework only. The old claim "smaller dependency tree" is therefore true for the shipped code, not for the dev tooling.

### 5.3 Measured by us: our own exploration

- [explorations/web](../../explorations/web) (Svelte 5.59.2, Vite 7.3.8): pages, a shared `Button`, `ServiceCard`, and a demo that calls the server. Production build in 0.94 s: 44.7 kB JS (17.2 kB gzip) and 0.8 kB CSS. No compiler warning.
- Accessibility check: a snippet with a missing `alt`, an unlabelled input, `role="banana"` and `href="#"` produced **3 accessibility warnings from the Svelte compiler** during the build, with no plugin installed.
- The full stack demo (server + web + database, and mobile once ready) lives in `explorations/` (server+web+db+mobile demo).

### 5.4 Cited: popularity and satisfaction (Stack Overflow Developer Survey 2026)

| Framework | Used by (% of respondents) | Admired (% who used it and want to keep using it) |
| --- | --- | --- |
| Svelte | 7.8 % | **59.4 %** |
| Vue.js | 17.2 % | 47.2 % |
| React | **41.5 %** | 46.7 % |
| Angular | 16.0 % | 42.1 % |

Svelte has the most satisfied users of the four; React has by far the most users (more people can take over a React codebase).

## 6. Libraries we will use for our tasks

All versions and dates checked on npm on 2026-12-01. Downloads are for the week 2026-11-23 to 2026-11-29.

| Our task | Package (latest) | Last release | Weekly downloads | Maturity / note |
| --- | --- | --- | --- | --- |
| Build and dev server | `vite` 8.4.0 | 2026-11-26 | 268 M | Industry standard |
| Routing (static SPA, no server code) | `@sveltejs/kit` 3.4.1 with `@sveltejs/adapter-static` 4.0.1 and `ssr = false` | 2026-11-25 | 4.5 M | Official. Used only as a static build: no `+server` files, no form actions. Alternative: `svelte-spa-router` 5.1.1 (52 k/week, one maintainer) |
| API client from OpenAPI | `openapi-typescript` 7.13.0 + `openapi-fetch` 0.17.0 | 2026-02-11 | 17.5 M | Generates TypeScript types from our OpenAPI file; a server change that breaks the client fails `tsc` |
| (alternative) | `@hey-api/openapi-ts` 0.99.0 | 2026-06-22 | 7.3 M | Generates a full SDK; still 0.x |
| Server data cache | `@tanstack/svelte-query` 6.4.7 | 2026-11-23 | 0.46 M | Same library as the React version (84 M/week) |
| Translations FR/EN | `@inlang/paraglide-js` 3.2.2 | 2026-11-10 | 1.3 M | Typed messages, unused ones removed from the bundle. We avoid `svelte-i18n` (last release 2024-10-21) |
| Forms and validation | `zod` 4.6.7, `sveltekit-superforms` 3.1.0, `formsnap` 2.1.0 | 2026-10 | 434 M / 0.33 M / 0.18 M | `formsnap` wires labels, descriptions and error messages with ARIA for us |
| Accessible widgets (dialog, menu, select) | `bits-ui` 2.22.0 | 2026-11-21 | 1.7 M | Headless components following WAI-ARIA patterns |
| A11y at build time | Svelte compiler (built in), `eslint-plugin-svelte` 3.24.1, `svelte-check` 4.7.9 | 2026-11 | 2.3 M / 4.8 M | Rule `svelte/no-at-html-tags` blocks raw HTML (XSS) |
| A11y in CI | `axe-core` 4.14.1 via `@axe-core/playwright` 4.14.1, Lighthouse CI | 2026-11-24 | 110 M / 26 M | Runs on every PR (see [choix-techniques.md](../choix-techniques.md)) |
| Unit and end-to-end tests | `vitest` 5.1.2, `@playwright/test` 1.65.1 | 2026-11 | 178 M / 131 M | Standard |
| Dependency scan (SEC-DEPS) | `npm audit` + Dependabot | built in | n/a | Blocks the PR on high severity |

For comparison, the React equivalents are richer (`react-aria-components` 1.22.1, `react-hook-form` 7.92.0 with 60 M/week, `react-i18next` 18.0.3 with 26 M/week). Vue has `vue-i18n` 11.4.24 and `reka-ui` 2.12.0, but `vee-validate` was last released on 2025-06-07. This is why Svelte gets 3 on C6 and React 5.

## 7. Maintenance and handover

What a new developer needs to continue the web client:

- **Setup:** Node LTS, `npm ci`, `npm run dev`. The whole stack also starts with Docker Compose.
- **Typing:** TypeScript in strict mode, plus `svelte-check` in CI. API types are generated from the OpenAPI file, so a server change shows up as a type error, not a runtime bug.
- **Structure:** SvelteKit's file-based routing (`src/routes/...`) is a convention a newcomer can follow without asking. Shared components go in `src/lib/components`.
- **Readability:** a `.svelte` file is HTML with a `<script>` and a `<style>` block. Reactivity is 4 runes. Someone who knows HTML and a bit of JS can read it on day one.
- **Docs:** the official docs and tutorial at svelte.dev are complete and versioned.
- **Known trap:** many answers online (and AI assistants) still show Svelte 4 syntax (`$:`, `export let`). Our `HOWTOCONTRIBUTE.md` must say "Svelte 5 runes only", and the linter flags the old syntax.
- **Hiring pool:** smaller than React (7.8 % vs 41.5 % of developers). The low learning curve makes this acceptable: a React or Vue developer can read our code quickly.

## 8. Ecosystem health

Checked 2026-12-01 on npm and GitHub.

| | Svelte | React | Vue |
| --- | --- | --- | --- |
| Latest stable | 5.59.2 (2026-11-25) | 19.3.1 (2026-10-14) | 3.5.46 (2026-11-20) |
| Current major since | 5.0.0, 2024-10-19 | 19.0.0, 2024-12-05 | 3.0.0, 2020-09-18 (3.5.0: 2024-09-03) |
| Stable releases, last 12 months | 81 | 29 | 21 |
| npm downloads per week | 9.8 M | 252 M | 25.5 M |
| GitHub stars / contributors | 90.1 k / 1,000+ | 253 k / 2,000+ | 55.2 k / 675 |
| Backing | Core maintainers paid by Vercel, plus community | React Foundation (Meta-originated) | Independent team, sponsors |
| Support policy | Latest major only, no LTS | Latest major only, no LTS | Latest major only, no LTS (Vue 2 ended 2023-12-31) |

None of the three has an LTS line, so we pin versions in the lockfile and let Dependabot propose updates. Svelte releases very often (small patch releases), which is a sign of activity, but it means we must read changelogs before upgrading.

## 9. Team factor

- **One team member has already built with Svelte.** That member can set up the skeleton (task W1), write the conventions, and review the other members' web code from day one.
- No one in the team has shipped a React or Vue project. With React, the web owner would learn JSX, hooks rules and the effect model during a 3-week MVP.
- Svelte templates are close to the HTML/CSS everyone knows, so the server and mobile members can fix a web bug without training.
- Honest limit: if the Svelte-experienced member is unavailable, the others still start from the official tutorial. We accept this because the learning curve is the lowest of the three (C3).

## 10. Decision

**Svelte 5 + Vite, in TypeScript, built as a static single-page app.** It gives accessibility feedback at build time, which matters because WCAG AA is graded and the builder is complex. Its code is the closest to plain HTML, so it is the easiest to hand over. It ships the least JavaScript (16.0 kB gzip measured, 9.7 kB in the krausest app). One member already knows it.

**Fallback: Vue 3.** Its single-file components and templates are the closest model to Svelte, so components and tests could be ported. We would switch if a library we need (for example an accessible component) is missing in Svelte and too costly to write.

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Smaller ecosystem: a library we need does not exist | Prefer framework-agnostic libraries (zod, openapi-fetch, axe-core); `bits-ui` covers the common accessible widgets; fallback Vue 3 |
| Online answers and AI assistants use Svelte 4 syntax | "Runes only" rule in `HOWTOCONTRIBUTE.md`, lint in CI |
| Using SvelteKit drifts into a full-stack app (server routes) | `adapter-static` + `ssr = false`; a PR adding a `+server` or `+page.server` file is rejected in review |
| Very fast release cadence breaks something | Lockfile, Dependabot PRs, CI must pass before merge |
| Raw HTML injection (XSS) | Lint rule `svelte/no-at-html-tags`; strict Content-Security-Policy in the web container |
| The builder becomes too complex to keep accessible | Wizard of form steps (When / Only if / Then), not a canvas; axe and keyboard checks on every PR |

## 12. Sources

- js-framework-benchmark, release chrome158: https://github.com/krausest/js-framework-benchmark/releases/tag/chrome158 (raw data: https://github.com/krausest/js-framework-benchmark/blob/chrome158/webdriver-ts-results/src/results.ts, results page: https://krausest.github.io/js-framework-benchmark/current.html)
- Stack Overflow Developer Survey 2026, technology data: https://survey.stackoverflow.co/2026/technology/data
- Svelte compiler warnings (a11y): https://svelte.dev/docs/svelte/compiler-warnings
- SvelteKit single-page apps: https://svelte.dev/docs/kit/single-page-apps
- eslint-plugin-svelte `no-at-html-tags`: https://sveltejs.github.io/eslint-plugin-svelte/rules/no-at-html-tags/
- Paraglide JS: https://inlang.com/m/gerre34r/library-inlang-paraglideJs
- openapi-typescript / openapi-fetch: https://openapi-ts.dev
- bits-ui: https://bits-ui.com
- axe-core: https://github.com/dequelabs/axe-core
- npm registry and download API (versions, dates, weekly downloads): https://www.npmjs.com and https://api.npmjs.org/downloads/point/last-week/svelte (same URL pattern for each package)
- GitHub repositories (stars, contributors): https://github.com/sveltejs/svelte, https://github.com/facebook/react, https://github.com/vuejs/core
- Vite: https://vite.dev

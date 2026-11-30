# Web front-end

Scope: web client (register, connect services, build automations, follow executions). Must reach WCAG 2.1 AA and support two languages.

## Criteria

| # | Criterion | Why |
| --- | --- | --- |
| C1 | Accessibility tooling | WCAG AA is mandatory and audited |
| C2 | Security | User content is displayed (XSS) |
| C3 | Learning curve | Team is new to front-end frameworks |
| C4 | OpenAPI client generation | The OpenAPI file is the contract |
| C5 | Ecosystem | Forms, i18n, routing |

## Comparison

| Option | C1 Accessibility | C2 Security | C3 Learning | C4 OpenAPI | C5 Ecosystem |
| --- | --- | --- | --- | --- | --- |
| **Svelte 5 + Vite** | Compiler warns on a11y errors at build time | No HTML injection by default, small dependency tree | Close to plain HTML/CSS/JS | Plain TS clients | Smaller |
| React + Vite | Best libraries (React Aria, Radix), lint only | Explicit `dangerouslySetInnerHTML`, large dependency tree | JSX and hooks take time | Same | Largest |
| Vue 3 | ESLint plugin, decent | Explicit `v-html` | Gentle | Same | Medium |

## Evidence

- [explorations/web](../../explorations/web): small Svelte 5 app (pages, shared `Button`, `ServiceCard`), builds with no warning.
- Measured: a snippet with a missing `alt`, an unlabelled input, `role="banana"` and `href="#"` gave 3 a11y warnings from the Svelte compiler.

## Decision

**Svelte 5 + Vite:** accessibility feedback at build time and code close to HTML, for a team new to front-end.

## Risks

Smaller ecosystem and fewer answers online. No canvas library needed since the builder is a form wizard.

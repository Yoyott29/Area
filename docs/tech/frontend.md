# Technology selection: web front-end

Status: decided · Scope: the web client (the builder lives here, see the project brief).

## Need

A web client where users register, connect services, build automations (the builder) and follow executions. It must reach WCAG 2.1 AA, be available in two languages, and be written by a team that is new to front-end frameworks.

## Criteria

| # | Criterion | Why it matters here |
| --- | --- | --- |
| C1 | Accessibility tooling | WCAG AA is mandatory and audited |
| C2 | Security defaults | Tokens and user content are displayed (XSS) |
| C3 | Learning curve | The team is new to the framework |
| C4 | Fit with OpenAPI client generation | The OpenAPI file is the contract with the server |
| C5 | Ecosystem for the builder | Forms, i18n, routing |

## Comparison (3 options)

| Option | C1 Accessibility | C2 Security | C3 Learning curve | C4 OpenAPI | C5 Ecosystem | 
| --- | --- | --- | --- | --- | --- |
| **Svelte 5 + Vite** | Compiler warns on missing labels, missing alt, invalid ARIA roles at build time | No HTML injection by default; `{@html}` is explicit and can be banned by lint; small dependency tree | Plain HTML/CSS/JS in `.svelte` files, very little framework vocabulary | Generators produce plain TypeScript clients | Smaller than React; i18n and routing libraries exist but are less standard |
| React + Vite | `eslint-plugin-jsx-a11y`, React Aria, Radix: best ecosystem, but linting only (not the compiler) | `dangerouslySetInnerHTML` is explicit; very large dependency surface | JSX, hooks and state rules take time | Same generators | Largest ecosystem (React Flow for a node canvas) |
| Vue 3 | `eslint-plugin-vuejs-accessibility`, decent | `v-html` is explicit | Gentle, good docs | Same generators | Good, mid-sized |

## Evidence

- [explorations/web](../../explorations/web) is a small Svelte 5 app (two pages, a shared `Button` component, a `ServiceCard` component). It builds with no warning.
- Measured, not read: compiling a snippet with `<img src="a.png">`, `<input type="text">`, `<div role="banana">` and `<a href="#">` with the Svelte compiler returned three accessibility warnings (`a11y_missing_attribute`, `a11y_unknown_role`, `a11y_invalid_attribute`) without running anything.
- Not measured yet: the same snippet on React and Vue, bundle sizes, and time to first working page by each member.

## Decision

**Svelte 5 + Vite.** The accessibility feedback comes at build time, which suits a team with no front-end experience, and the code stays close to HTML, CSS and JavaScript.

## Consequences and risks

- Smaller ecosystem: if the builder needs a canvas library, React Flow would push us to React (plan B). We avoid this risk by choosing a form-based wizard for the builder (see [choix-techniques.md](../choix-techniques.md)).
- Fewer tutorials and answers online than React.

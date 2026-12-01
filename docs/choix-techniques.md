# Technical choices

Each layer was scored on the same kinds of criteria: the layer's own requirements (accessibility, security, contract, background work, integrity...), plus **maintainability / handover**, **libraries for our tasks**, **alive / support policy** and the **team factor**. Scores are backed by cited public benchmarks and by measurements we ran ourselves (2026-12-01). Details, weights and sources are in each document.

| Layer | Choice | Compared with | Score (choice vs runner-up, /5) | Why in one line | Document |
| --- | --- | --- | --- | --- | --- |
| Web front-end | Svelte 5 + Vite (TypeScript) | React, Vue | 4.35 vs 3.95 | Accessibility warnings at build time, code closest to HTML, smallest bundle (16 kB gzip measured), one member knows it | [tech/frontend.md](tech/frontend.md) |
| Back-end | ASP.NET Core 10 LTS (C#, minimal APIs) | TypeScript/Fastify, Go | 4.70 vs 3.65 | Security, background jobs and OpenAPI built in, supported to 2028-11, server owner knows C# | [tech/backend.md](tech/backend.md) |
| Persistence | PostgreSQL 18 | SQLite, MongoDB | 4.95 vs 4.05 | Unique constraints dedup hook events even with 8 concurrent writers (measured), `jsonb` for node settings, everyone knows SQL | [tech/persistence.md](tech/persistence.md) |
| Mobile (Android) | Flutter | Kotlin + Compose, React Native, .NET MAUI, Capacitor | 4.45 vs 4.30 | Simplest entry for a team that has never built mobile: one codebase, hot reload, Dart close to C#; Compose is the fallback | [tech/mobile.md](tech/mobile.md) |

Evidence: the Svelte exploration in [explorations/web](../explorations/web), and the full demo in `explorations/` (ASP.NET Core API + PostgreSQL + Svelte + Flutter, one button each, started with Docker Compose). Local benchmarks (bundle sizes, server startup and memory, concurrent dedup) are described with their method in each document so they can be rerun; the scripts are in [explorations/benchmarks](../explorations/benchmarks).

## Accessibility

- **Target:** WCAG 2.1 AA on web and mobile, with an audit report before the final delivery.
- **Builder as a wizard, not a canvas:** three steps (When, Only if, Then) made of form fields, usable with keyboard and screen reader. A drag-and-drop canvas is much harder to make accessible.
- **Contrast** at least 4.5:1, touch targets at least 44 px, visible focus, logical tab order.
- **Never color alone:** every status (succeeded, failed, pending) also has a text label.
- **Translatable API errors** (code + message), announced in French and English.
- **Tests:** axe-core and Lighthouse in CI on web, keyboard checks, NVDA on web, TalkBack on mobile.

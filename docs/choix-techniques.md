# Justified technical choices

We keep ASP.NET Core, PostgreSQL, Svelte and Flutter because they best meet the three constraints of the project: an OpenAPI contract tested in CI, autonomous hooks (the server works without a logged-in user) and two WCAG AA-compliant clients.

Each layer has its own selection document: criteria, comparison of several options (including security), evidence, decision and consequences.

| Layer | Document | Choice | Alternatives compared | Evidence today |
| --- | --- | --- | --- | --- |
| Web front-end | [tech/frontend.md](tech/frontend.md) | Svelte 5 + Vite | React, Vue | Exploration code and measured compiler warnings |
| Back-end | [tech/backend.md](tech/backend.md) | ASP.NET Core 10 (C#) | TypeScript/Fastify, Go | None yet (spike planned) |
| Persistence | [tech/persistence.md](tech/persistence.md) | PostgreSQL | SQLite, MongoDB | None yet (spike planned) |
| Mobile (Android) | [tech/mobile.md](tech/mobile.md) | Flutter | Kotlin + Compose, React Native, Capacitor, PWA | None yet (spike planned) |

## Accessibility: what we commit to

- **Target level** WCAG 2.1 AA on web and mobile, with an audit report committed to the repository.
- **A wizard rather than a drag-and-drop canvas** to create an automation: three steps (When, Only if, Then) made of form fields, usable with a keyboard and a screen reader. A canvas of nodes connected with the mouse would be far more expensive to make accessible.
- **Contrast** of at least 4.5:1 for text, touch targets of at least 44 px, visible focus, logical tab order.
- **No information conveyed by color alone**: every status (succeeded, failed, pending) also has a text label.
- **Structured API errors** (code + translatable message), so clients can announce them properly in French and English.
- **Tests**: axe-core and Lighthouse in CI on the web, manual keyboard checks, with NVDA on web and TalkBack on mobile.

The judgments in the tables are the team's, based on reading the documentation, not measurements. Measurements will come from the exploration mini-project (`explorations/`).

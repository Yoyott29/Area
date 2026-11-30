# Technical choices

| Layer | Choice | Compared with | Document |
| --- | --- | --- | --- |
| Web front-end | Svelte 5 + Vite | React, Vue | [tech/frontend.md](tech/frontend.md) |
| Back-end | ASP.NET Core 10 (C#) | TypeScript/Fastify, Go | [tech/backend.md](tech/backend.md) |
| Persistence | PostgreSQL | SQLite, MongoDB | [tech/persistence.md](tech/persistence.md) |
| Mobile (Android) | Flutter | Kotlin + Compose, React Native, Capacitor, PWA | [tech/mobile.md](tech/mobile.md) |

Evidence today: the Svelte exploration in [explorations/web](../explorations/web). Server, database and mobile spikes are planned before the MVP.

## Accessibility

- **Target:** WCAG 2.1 AA on web and mobile, with an audit report before the final delivery.
- **Builder as a wizard, not a canvas:** three steps (When, Only if, Then) made of form fields, usable with keyboard and screen reader. A drag-and-drop canvas is much harder to make accessible.
- **Contrast** at least 4.5:1, touch targets at least 44 px, visible focus, logical tab order.
- **Never color alone:** every status (succeeded, failed, pending) also has a text label.
- **Translatable API errors** (code + message), announced in French and English.
- **Tests:** axe-core and Lighthouse in CI on web, keyboard checks, NVDA on web, TalkBack on mobile.

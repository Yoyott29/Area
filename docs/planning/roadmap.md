# Roadmap

3 weeks, from the Plan defense to the **MVP** (end of week 4 of the project). Tasks are tracked in the **GitHub Project**; this file is the reference.

**MVP workflow:** GitHub new issue → if label is "bug" → Discord message + Gmail mail (otherwise Discord only).

## Method and tools

- One-week sprints (Monday to Friday) with a team meeting every Friday: review, retro, planning. One file per sprint in [sprints/](sprints/README.md).
- One branch per task, pull request with one mandatory review, `main` protected.
- CI (GitHub Actions) runs lint, tests and build on every pull request.

## Roles

| Role | Owns | Additional features | Architecture question |
| --- | --- | --- | --- |
| **Server** | API, database, auth, workflow engine, OpenAPI | ENG-EXT, ENG-RETRY | How does the engine run a workflow, pass data between nodes and handle a failed step? |
| **Flexible** (mainly server) | Connectors, OAuth2, hooks, CI, Docker | SEC-CRYPTO, SYS-HEALTH | How do hooks detect new events without triggering twice? |
| **Web** | Web client | SEC-DEPS, ENG-ADR | How do we make the workflow builder accessible (wizard vs canvas)? |
| **Mobile** | Flutter app, `.apk` | SEC-AUTH | How does the mobile app log in securely (PKCE, token storage, configurable server)? |

## Services, actions and reactions

Required: S ≥ 5 (half with OAuth2), A + R ≥ 10.

| Service | Auth | Actions | Reactions | When |
| --- | --- | --- | --- | --- |
| Timer | none | Every X minutes / at a time | none | MVP |
| GitHub | OAuth2 | New issue, new pull request | Create an issue | MVP |
| Discord | Webhook | none | Send a message | MVP |
| Gmail | OAuth2 | New mail, mail with attachment | Send a mail | MVP (1 action + reaction) |
| Google Drive | OAuth2 | New file | Save a file | Final |
| Google Calendar | OAuth2 | Upcoming event | Create an event | Final |

Final: **S = 6** (4 OAuth2), **A = 7**, **R = 5**, **A + R = 12**.

## Tasks

### Server

| ID | Task | Week | Depends on |
| --- | --- | --- | --- |
| S1 | Server skeleton, OpenAPI served | W1 | none |
| S2 | Database schema and migrations | W1 | S1 |
| S3 | Register, confirm account, log in | W1–W2 | S2 |
| S4 | Node interface and registry (ENG-EXT) | W1–W2 | S1 |
| S5 | Save and validate workflows | W2 | S2, S4 |
| S6 | OIDC login | W2–W3 | S3 |
| S7 | Engine: run nodes, condition, run history | W3 | S5, F5 |
| S8 | Retries and duplicate protection (ENG-RETRY, start) | W3 | S7 |
| S9 | Docs: workflow model, persistence model | W3 | S7 |

### Flexible

| ID | Task | Week | Depends on |
| --- | --- | --- | --- |
| F1 | CI: lint, tests, build on every PR | W1 | none |
| F2 | Docker Compose: database, server, web | W1–W2 | S1 |
| F3 | Timer service and scheduler | W1 | S1 |
| F4 | OAuth2 connection and token storage | W1–W2 | S3 |
| F5 | Hook runner without duplicate triggers | W2 | S2, F3 |
| F6 | `about.json` from the node registry | W2 | S4 |
| F7 | GitHub and Discord connectors | W2 | S4, F4 |
| F8 | OpenAPI contract test in CI | W2 | S1, F1 |
| F9 | `/health` endpoint (SYS-HEALTH) | W2 | S1 |
| F10 | Gmail connector | W3 | F4 |
| F11 | Tokens encrypted at rest (SEC-CRYPTO) | W3 | F4 |

### Web

| ID | Task | Week | Depends on |
| --- | --- | --- | --- |
| W1 | Skeleton, shared components, FR/EN | W1 | none |
| W2 | Register and login screens, API client from OpenAPI | W1–W2 | S1, S3 |
| W3 | ADRs: first 3 decision records (ENG-ADR) | W1–W3 | none |
| W4 | Dependency scan in CI (SEC-DEPS) | W2 | F1 |
| W5 | Services screen, connect with OAuth2 | W2 | F4, F6 |
| W6 | Builder wizard: When / Only if / Then | W2–W3 | S5, F6 |
| W7 | Automations list and executions | W3 | S7 |
| W8 | Accessibility pass (axe, keyboard, contrast) | W3 | W5–W7 |

### Mobile

| ID | Task | Week | Depends on |
| --- | --- | --- | --- |
| M1 | Flutter spike tested with TalkBack | W1 | none |
| M2 | Configurable server address and login | W2 | S3 |
| M3 | Secure login: PKCE, secure token storage (SEC-AUTH, start) | W2–W3 | M2, S6 |
| M4 | Automations list (on/off), executions, FR/EN | W3 | S7, M2 |
| M5 | `.apk` built by Docker Compose | W3 | M4, F2 |
| M6 | MVP demo script | W3 | S7, W6, M4 |

## Checkpoints

| When | We can show |
| --- | --- |
| End of W1 | Compose starts, CI runs, clients show a skeleton |
| Middle of W2 | OpenAPI stable, clients build against it |
| End of W2 | GitHub issue → Discord message (without the engine) |
| Middle of W3 | MVP workflow runs, both clients display it |
| Last 2 days | Feature freeze, fixes, demo rehearsal |

## Risks

| Risk | Mitigation |
| --- | --- |
| Server is a bottleneck | Schema and OpenAPI agreed by end of W1; Flexible takes server tasks |
| Google OAuth2 needs test users | Create them in W1, start with GitHub |
| Flutter build in Docker fails | Build the `.apk` outside Docker for the MVP and document it |

## After the MVP

Drive and Calendar connectors, remaining additional features, accessibility audit report, `README.md` and `HOWTOCONTRIBUTE.md`, post-mortem, final defense.

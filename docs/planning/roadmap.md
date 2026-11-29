# Roadmap: 3 weeks, 4 members

Status: **draft for the team to adjust.**

## Assumptions

- The 3 weeks run from the Plan defense to the **MVP deadline** (week 4 of the project). Final-product work comes after and is only listed at the end.
- M = 4 members, named Member 1 to 4 (replace with real names).
- Feature work shown here uses only features that appear in every proposed option of [additional-features.md](../additional-features.md): **ENG-EXT** and **SEC-CRYPTO**. Other selected features get a slot per member (see "Reserved slot"), once the team chooses.
- MVP requirements (from the brief): reproducible deployment, one workflow end to end (trigger, 2+ reactions, 1 condition), first architecture doc, updated plan, CI on every contribution, OpenAPI served, progress on at least one third of the selected points.

## Targets for services, actions and reactions

Brief: S ≥ 1 + M = 5 (at least half need OAuth2), A + R ≥ 2M + 2 = 10.

| Service | Auth | Actions (A) | REActions (R) | Real use | Target |
| --- | --- | --- | --- | --- | --- |
| Timer (internal) | none | Every X minutes / at a time | none | Reminders, periodic checks | MVP |
| GitHub | OAuth2 | New issue, new pull request | Create an issue | Issues to Discord | MVP |
| Discord | Webhook (no OAuth) | none | Send a message | Notifications | MVP |
| Gmail | OAuth2 | New mail, mail with attachment | Send a mail | Invoice mails | MVP (first action + reaction), rest final |
| Google Drive | OAuth2 | New file | Save a file | Backup attachments | Final |
| Google Calendar | OAuth2 | Upcoming event | Create an event | Deadlines | Final |

Totals at final: **S = 6** (4 with OAuth2), **A = 7** (Timer 1, GitHub 2, Gmail 2, Drive 1, Calendar 1), **R = 5** (GitHub, Discord, Gmail, Drive, Calendar), **A + R = 12** ≥ 10.

Demo workflows:
- **MVP**: GitHub new issue → condition (issue has label "bug") → yes: Discord message + Gmail mail; no: Discord message only.
- **Final (4 reactions)**: Gmail mail with attachment → condition (sender is a known client) → yes: Drive save + Discord message + Calendar event + GitHub issue.

## Roles

| Member | Role | Why this split |
| --- | --- | --- |
| Member 1 | Server core: API, database, authentication, workflow engine | One person owns the data model and the engine, which everything depends on |
| Member 2 | Integrations: OAuth2, connectors, hooks, token security | Isolated from the engine through the node interface |
| Member 3 | Web client: all screens, builder, i18n, accessibility | The builder is web only, so this is the largest client |
| Member 4 | Mobile client + infrastructure: Compose, CI, OpenAPI test, `.apk` | Mobile is a read/monitor client, so it fits with the delivery pipeline |

## Tasks

`W1`, `W2`, `W3` = week. "Done when" is what we can show live.

### Member 1: server core

| ID | Task | Week | Depends on | Done when |
| --- | --- | --- | --- | --- |
| S1 | Server skeleton, health route, OpenAPI file and browsable UI | W1 | none | UI opens in the browser |
| S2 | Database schema v1 and migrations (users, subscriptions, workflows, nodes, runs, seen_events) | W1 | S1 | Migration runs on an empty database |
| S3 | Local authentication: register, confirm account, log in | W1–W2 | S2 | Account confirmed and token returned |
| S4 | Node interface and registry at startup (ENG-EXT) | W1–W2 | S1 | A dummy node is registered without touching the engine |
| S5 | Workflow model and validation at save (one trigger, at most one condition, no nesting, key paths checked) | W2 | S2, S4 | Invalid workflows are refused with a clear error |
| S6 | OIDC login linked to local users | W2–W3 | S3 | Log in with an external account |
| S7 | Workflow engine: walk nodes, substitute data, branches, store run records | W3 | S5, C4 | MVP demo workflow runs end to end |
| S8 | Docs: workflow model, failure semantics, persistence model | W3 | S7 | Documents committed and consistent with the code |

### Member 2: integrations and hooks

| ID | Task | Week | Depends on | Done when |
| --- | --- | --- | --- | --- |
| C1 | Catalogue of services/actions/reactions served as `about.json` from the node registry | W2 | S4 | Web client lists services without a hard-coded list |
| C2 | OAuth2 connection flow and storage of delegated tokens | W1–W2 | S3 | A user connects GitHub and the token is stored |
| C3 | Timer service and internal scheduler | W1 | S1 | Timer fires on a schedule with nobody logged in |
| C4 | Hook runner: poll, deduplicate through a unique constraint on seen events, start workflows | W2 | S2, C3 | The same event never triggers twice |
| C5 | GitHub connector: new issue action, create issue reaction | W2 | C2, S4 | Issue created on GitHub triggers a run |
| C6 | Discord connector: send message reaction | W2 | S4 | Message appears in Discord |
| C7 | Gmail connector: new mail action, send mail reaction | W3 | C2, S4 | Mail received triggers a run |
| C8 | Encrypt tokens at rest with an authenticated cipher, key outside the repository (SEC-CRYPTO) | W3 | C2 | Database shows ciphertext, tampered token refused |
| C9 | Reserved slot: one more selected feature in its area (security, systems or AI) | W3 | decision | Defined once features are chosen |

### Member 3: web client

| ID | Task | Week | Depends on | Done when |
| --- | --- | --- | --- | --- |
| W1 | Web skeleton: routing, layout, shared `Button` and `Input` components, FR/EN setup | W1 | none | Two languages switch on the home page |
| W2 | Register, confirm and log-in screens, API client generated from OpenAPI | W1–W2 | S1, S3 | A user registers and logs in from the browser |
| W3 | Services screen from `about.json`, connect through OAuth2 | W2 | C1, C2 | A service shows as connected |
| W4 | Builder as a three-step wizard: When, Only if, Then, with key-path suggestions | W2–W3 | C1, S5 | The MVP demo workflow is created from the UI |
| W5 | Automations list (enable/disable) and executions screen | W3 | S7 | A run appears with its status |
| W6 | Accessibility pass (axe, keyboard, contrast) and first audit notes | W3 | W2–W5 | No blocking issue on the main flow, notes committed |

### Member 4: mobile and infrastructure

| ID | Task | Week | Depends on | Done when |
| --- | --- | --- | --- | --- |
| D1 | Flutter spike: list with toggle, tested with TalkBack on a device | W1 | none | Spike note committed |
| D2 | CI: lint, tests and build on every pull request, failure visible on the PR | W1 | none | A broken commit shows a red check |
| D3 | Docker Compose: database, server, web client | W1–W2 | S1 | One command starts the stack |
| D4 | OpenAPI contract test (fails when implementation and description differ) | W2 | S1 | Changing a response field turns CI red |
| D5 | Mobile: configurable server address and login | W2 | S3 | App connects to the chosen server |
| D6 | Mobile: automations list with enable/disable, executions list, FR/EN, accessibility | W3 | S7, D5 | Same data as the web client |
| D7 | Android `.apk` built by the stack | W3 | D6, D3 | `.apk` installs on a phone |
| D8 | MVP demo script and fallback recording | W3 | S7, W4, D6 | Rehearsed once end to end |

## Roadmap per member

| Member | Week 1 | Week 2 | Week 3 |
| --- | --- | --- | --- |
| **1: Server core** | S1, S2, S3 (start), S4 (start) | S3, S4, S5, S6 (start) | S6, S7, S8 |
| **2: Integrations** | C2 (start), C3 | C1, C2, C4, C5, C6 | C7, C8, C9 |
| **3: Web client** | W1, W2 (start) | W2, W3, W4 (start) | W4, W5, W6 |
| **4: Mobile + infra** | D1, D2, D3 (start) | D3, D4, D5 | D6, D7, D8 |

## Cross-member checkpoints

| When | Checkpoint | Who |
| --- | --- | --- |
| End of W1 | Skeleton server answers, CI is red/green, Compose starts, web skeleton shows | All |
| Middle of W2 | OpenAPI file stable enough for clients to generate against | Members 1, 3, 4 |
| End of W2 | One connector works from hook to reaction in isolation | Members 1, 2 |
| Middle of W3 | Engine runs the MVP workflow, clients show it | All |
| Last 2 days of W3 | Freeze features, fix, rehearse demo | All |

## Risks

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Member 1 is a bottleneck: engine, auth and schema | Everyone waits | Agree on schema and node interface by the end of W1 and publish OpenAPI early |
| Flutter build in Docker takes longer than planned | No `.apk` at MVP | D1 spike in W1; if blocked, build the `.apk` outside Docker for MVP and document it |
| OAuth2 apps (Google) need verification or test users | Gmail blocked | Create test users in W1, start with GitHub |
| Web client is the biggest single workload | Late accessibility pass | Member 4 takes over W6 notes if W4 slips |

## After the MVP (not planned in detail)

Drive and Calendar connectors, the 4-reaction demo workflow, remaining selected features, the full accessibility audit report, `README.md` and `HOWTOCONTRIBUTE.md`, post-mortem and final defense.

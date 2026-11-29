# Additional features: options to weigh

Status: **proposal, nothing decided yet.** The team chooses.

## Constraints (from the brief)

- 4 members, so **D ≥ 2 × 4 = 8** difficulty points (category 1 = small, 2 = medium, 3 = large).
- A feature counts only if **every** acceptance criterion can be observed live. A half-done feature gives zero points.
- Choose against the group's weaknesses, and across several domains when possible.
- The selection can be revised once, at the MVP milestone (week 4), then it is frozen.
- At the MVP, observable progress is expected on at least one third of the selected points.
- Security features (SEC-*) each need an evidence note (attack, reproduction, observation, protection, result, limits).

## Catalogue at a glance

| Id | Points | Domain | Main work | Main risk |
| --- | --- | --- | --- | --- |
| ENG-ADR | 1 | Engineering | Write 3+ decision records, one on the workflow engine | Records written late and not defensible |
| SEC-DEPS | 1 | Security | Dependency scan in CI on server and both clients | Blocking threshold fails often at first |
| SYS-HEALTH | 1 | Systems | Health endpoint, one check per dependency, under 1 s | Timeouts on unreachable dependencies |
| SYS-SECRETS | 1 | Systems | Secret scan, `.env.example`, no secret in logs | History already contains a secret |
| AI-PROMPT | 1 | AI | Versioned prompts, compare two versions | Needs an AI use case to exist |
| ENG-ADMIN | 2 | Engineering | Admin role and area, audit log, disable users/services | Hiding tokens from admins |
| ENG-EXT | 2 | Engineering | Common node interface, registration at startup, `about.json` from it | Design must be right early |
| ENG-RETRY | 2 | Engineering | Bounded retries, idempotent reactions, dead letter store, replay | Idempotency on third-party APIs |
| SEC-AUTH | 2 | Security | Redirect allow list, replay protection, PKCE, rate limits, on web and mobile | Covers mobile login too |
| SEC-CRYPTO | 2 | Security | Tokens encrypted at rest (authenticated cipher), key outside repo/DB, rotation doc | Key handling |
| SEC-GDPR | 2 | Security | Data inventory, export, deletion, retention | Deletion across tables and backups |
| SEC-SSRF | 2 | Security | Block private ranges, DNS rebinding, redirects, timeouts | Needs a user-controlled outbound call (e.g. webhook node) |
| SYS-BACKUP | 2 | Systems | Scheduled backup, one-command restore | Proving a real restore |
| SYS-RELEASE | 2 | Systems | Images tagged by commit, release on tag, auto rollback | Heavy CI work |
| AI-EVAL | 2 | AI | Labelled set, metric, two dated measures | **Requires AI-NODE** |
| AI-GUARD | 2 | AI | 20 attack payloads, PII removal and restore | Deterministic implementation required |
| AI-MULTIMODAL | 2 | AI | Voice/image to text node | Size/format limits |
| AI-REVIEW | 2 | AI | Human approval node, survives restart | Needs suspended-run persistence |
| ENG-ASYNC | 3 | Engineering | Job queue, separate worker, no lost work | Broker + worker in Compose |
| ENG-TEMPLATES | 3 | Engineering | Export/import portable AREA without credentials | Validation of tampered files |
| SEC-THREAT | 3 | Security | Threat model, attack chain played for real, 2 detections | Needs a running product |
| SYS-OBS | 3 | Systems | Run records, metrics, provisioned dashboard | Several tools at once |
| SYS-K8S | 3 | Systems | Manifests, replicas, run on a cluster | New platform for everyone |
| AI-NODE | 3 | AI | AI node behind an abstraction, quotas, dry run | Cost control and provider dependence |

## Option A: simplest (8 points, 6 features)

**ENG-ADR (1) + SEC-DEPS (1) + SYS-HEALTH (1) + SYS-SECRETS (1) + ENG-EXT (2) + SEC-CRYPTO (2) = 8**

| Pros | Cons |
| --- | --- |
| Four 1-point features are mostly CI and documentation: quick, low risk | Exactly at the threshold: if one feature fails, D drops below 8 |
| ENG-EXT and SEC-CRYPTO directly help the common base (connectors, tokens) | Little learning outside the comfort zone (no async, no observability) |
| Easy to demo live, few moving parts | Three of four 1-pointers are almost free, so the evaluator may see a shallow selection |
| Leaves time for the common base and accessibility | Low ambition may not be valued against "choose against your weaknesses" |

## Option B: balanced (11 points, 7 features) — a possible default

**ENG-ADR (1) + SEC-DEPS (1) + SYS-HEALTH (1) + ENG-EXT (2) + SEC-CRYPTO (2) + ENG-RETRY (2) + SEC-AUTH (2) = 11**

| Pros | Cons |
| --- | --- |
| 3 points of margin above 8: one 2-point feature can fail | More work to observe before the MVP |
| Spans 3 domains (engineering, security, systems) | ENG-RETRY idempotency is harder than it looks |
| Retries, auth hardening and encryption all strengthen the product's weakest points | SEC-AUTH must also be demonstrated on mobile |
| ENG-RETRY does not require a broker (never requires ENG-ASYNC) | |

## Option C: most complex (13 points, 5 features)

**ENG-ASYNC (3) + SYS-OBS (3) + SEC-THREAT (3) + SEC-CRYPTO (2) + ENG-EXT (2) = 13**

| Pros | Cons |
| --- | --- |
| Most to learn: queues, workers, metrics and dashboards, threat modelling | A 3-point feature that is not fully delivered counts for zero, and costs far more time |
| Strong material for the defense and post-mortem | ENG-ASYNC, SYS-OBS and the common base all touch the engine at the same time |
| Large margin if everything works (5 points above the threshold) | Several new tools (broker, metrics, dashboard) in Docker Compose in 3 weeks |
| | SEC-THREAT needs the whole product to exist before the chain can be played |

## Dependencies and overlaps to know

- **AI-EVAL requires AI-NODE** (both count).
- ENG-RETRY never requires ENG-ASYNC; SYS-HEALTH, SYS-K8S and SYS-RELEASE do not require each other.
- ENG-ADMIN links to SYS-OBS records when both are selected.
- SEC-CRYPTO and SYS-BACKUP interact: tokens in backups must be encrypted or the protection documented.
- SEC-SSRF only makes sense if a node makes user-controlled outbound requests (for example an HTTP/webhook node).
- ENG-EXT is a good base for everything else: if connectors share one interface, adding services is cheap.

## Questions to answer before choosing

1. Which members are weakest in security, systems or engineering? (The brief asks to choose against weaknesses.)
2. Do we accept a selection exactly at 8, with no margin?
3. Which feature gives value to the common base itself (ENG-EXT, SEC-CRYPTO, ENG-RETRY do)?
4. Who owns each feature? Each owner must be able to defend it alone.

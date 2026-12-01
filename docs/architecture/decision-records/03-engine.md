# 03 - How the engine detects and runs events

- **Status:** Proposed
- **Date:** 2026-12-01
- **Deciders:** AREA team (Flexible role for hooks, Server role for the engine)
- **Related:** [area.md section 7](../area.md#7-hooks-and-engine-execution-model), ENG-RETRY, [02](02-workflow-storage.md)

## Why this deserves a record

This is the workflow engine decision (ENG-ADR requires one). It decides how events are detected with nobody logged in, why the same event never fires twice, and how retries avoid duplicate side effects.

## Context

Hooks must run without any client open and must not treat the same occurrence as new indefinitely (subject). The demo runs on a laptop with Docker Compose, without a public URL. Third-party APIs fail transiently. ENG-RETRY requires bounded retries with growing delays, no broker, a dead letter store and replay.

## Considered options

1. **Webhooks** (the service calls us).
2. **Polling** from an in-process `BackgroundService`, PostgreSQL as the work queue, dedup by a unique constraint.
3. **Polling with a job library** (Hangfire or Quartz.NET) for scheduling and retries.
4. **A broker** (RabbitMQ, Redis streams) between hooks and workers.

## Decision

Option 2.

- `HookScheduler` (BackgroundService) claims due areas with `FOR UPDATE SKIP LOCKED`, calls `PollAsync` with the stored cursor, and for each event inserts `seen_events (area_id, event_key)` **and** a `runs` row in the same transaction. A conflict on the primary key means "already seen": no run.
- First poll after enabling marks existing items as seen without firing.
- `RunWorker` (BackgroundService) claims queued runs, executes nodes in order, persists each step. Retries: 4 attempts, 5 s / 15 s / 45 s with jitter, from configuration. Exhausted, permanent or unknown-outcome failures go to `dead_letter`; replay skips succeeded steps.
- Webhooks may be added later for GitHub, feeding the same `seen_events` -> `runs` pipeline.

## Consequences

**Positive**
- Works on any machine, no public URL, no extra container.
- Correctness comes from a database constraint, not from in-memory state: survives restarts, crashes and two concurrent instances.
- Missed events are caught up by the next poll (cursor), unlike webhooks sent while we were down.
- Two classes and plain SQL: understandable and testable by the whole team.

**Negative (accepted)**
- Latency of up to one poll interval (30-60 s) instead of seconds.
- API quota spent on polls; mitigated with ETag conditional requests (GitHub) and history ids (Gmail), and a minimum interval.
- `seen_events` grows with every event; needs a retention rule.
- We write our own retry/backoff and claiming code instead of reusing Hangfire's dashboard and retries.
- Reactions whose outcome is unknown after a timeout and that cannot check for a previous effect (Discord) are not retried automatically: a human replays them.

## What the product would look like under the rejected options

- **Webhooks only:** the demo needs an ngrok-style tunnel; each service registration creates a webhook on GitHub; Gmail needs Google Pub/Sub; events during downtime are lost unless the provider retries.
- **Hangfire/Quartz:** an extra dependency and its tables; retries and a dashboard for free, but our dedup and per-step idempotency still have to be written, and the team learns one more framework.
- **Broker:** one more container to run, monitor and back up; required only for ENG-ASYNC, which we did not select.

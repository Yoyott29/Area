# Technology selection: persistence

Status: decided · Scope: users, subscriptions, delegated tokens, workflows, executions, seen events.

## Need

Store relational data (users, subscriptions, workflows, runs), deduplicate events seen by hooks, keep workflow node configuration, and encrypt third-party tokens at rest.

## Criteria

| # | Criterion | Why it matters here |
| --- | --- | --- |
| C1 | Integrity and transactions | A run and its history must not diverge |
| C2 | Deduplication | The same event must not trigger twice |
| C3 | Flexible configuration | Each node type has different parameters |
| C4 | Concurrency | A separate worker may write at the same time as the server |
| C5 | Operational cost | One more container to run and back up |

## Comparison (3 options)

| Option | C1 Integrity | C2 Deduplication | C3 Flexibility | C4 Concurrency | C5 Operations |
| --- | --- | --- | --- | --- | --- |
| **PostgreSQL** | Full transactions, foreign keys | Unique constraint makes duplicates impossible | `jsonb` for node configuration, still queryable | Many concurrent writers | One more container, standard backup tools |
| SQLite | Transactions, foreign keys | Unique constraint | JSON functions, limited | Single writer: weak fit for a separate worker | No server at all |
| MongoDB | Single-document atomicity; multi-document transactions are possible but heavier | Unique index | Natural for documents | Good | One more container; relations (users, subscriptions, runs) rebuilt by hand |

## Security notes

- Tokens must be encrypted before storage whatever the database (the key lives outside the database).
- PostgreSQL gives per-role permissions, so the application user can be denied `UPDATE` on finished run records if the observability feature requires it.

## Evidence

- Not available yet. No database code exists in the repository.
- Planned spike: a `seen_events` table with a unique constraint, inserting the same event twice from two processes.

## Decision

**PostgreSQL.** The unique constraint answers deduplication directly, `jsonb` covers varied node configuration, and several writers are supported.

## Consequences and risks

- One extra container in Docker Compose and a backup procedure to write.
- SQLite remains an option for local unit tests only.

# Persistence

Scope: users, subscriptions, tokens, workflows, executions, seen events.

## Criteria

| # | Criterion | Why |
| --- | --- | --- |
| C1 | Integrity and transactions | A run and its history must not diverge |
| C2 | Deduplication | The same event must not trigger twice |
| C3 | Flexible configuration | Each node type has different parameters |
| C4 | Concurrency | Hooks and API write at the same time |
| C5 | Operations | One more container to run and back up |

## Comparison

| Option | C1 Integrity | C2 Dedup | C3 Flexibility | C4 Concurrency | C5 Operations |
| --- | --- | --- | --- | --- | --- |
| **PostgreSQL** | Transactions, foreign keys | Unique constraint | `jsonb`, queryable | Many writers | One container, standard backups |
| SQLite | Transactions, foreign keys | Unique constraint | Limited JSON | Single writer | No server |
| MongoDB | Single-document atomicity | Unique index | Natural | Good | Relations rebuilt by hand |

## Security

- Tokens are encrypted before storage, key outside the database (SEC-CRYPTO).
- Per-role permissions limit what the application user can modify.

## Evidence

No database code yet. Planned spike: insert the same event twice from two processes into a table with a unique constraint.

## Decision

**PostgreSQL:** unique constraints for deduplication, `jsonb` for node configuration, concurrent writers.

## Risks

One more container and a backup procedure to write.

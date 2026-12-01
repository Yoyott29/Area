# 02 - How a workflow is stored

- **Status:** Proposed
- **Date:** 2026-12-01
- **Deciders:** AREA team (Server role, Web role for the builder format)
- **Related:** [area.md section 5](../area.md#5-how-a-users-area-is-stored), [persistence.md](../../tech/persistence.md), [01](01-connectors.md)

## Why this deserves a record

The workflow format is the contract between the web builder, the API, the validator and the engine, and it is what the jury asked about ("JSON?"). It also decides how hard save-time validation, versioning and a future export feature are.

## Context

A workflow is one trigger, reactions, at most one condition with two branches that never merge. Each node type has its own parameters (a repository for GitHub, a recipient for Gmail). A workflow is always loaded and saved as a whole, is small (fewer than ~25 nodes), and the scheduler must quickly find the enabled workflows whose trigger is due.

## Considered options

1. **Fully relational:** `areas`, `area_nodes (position, branch, type)`, `area_node_params (key, value)`.
2. **One jsonb document** per workflow, nothing else.
3. **Hybrid:** the graph in `areas.definition jsonb`; scheduler fields (`enabled`, `trigger_type`, `poll_interval_seconds`, `next_poll_at`, `trigger_state`) as real, indexed columns. Executions (`runs`, `run_steps`) relational.

For the shape of the document: a generic graph (`nodes` + `edges`) versus a **structured** document (`trigger`, `steps[]`, `condition?`, `then[]`, `else[]`).

## Decision

Option 3 (hybrid), with the **structured** document shape, `schemaVersion: 1`, validated on save by a JSON Schema ([workflow.schema.json](../examples/workflow.schema.json)) plus a C# semantic validator (node types, params, references, connections). Empty branches are valid and end the run.

## Consequences

**Positive**
- The API body, the stored row and the engine input are the same JSON: no mapping layer.
- The structured shape makes forbidden workflows (nested conditions, merging branches, cycles) impossible to express, so the validator has less to check.
- Different parameter shapes per node type need no EAV table.
- Versioning is a field; exporting a workflow (ENG-TEMPLATES, if ever chosen) is copying the document.

**Negative (accepted)**
- No foreign keys inside the graph: integrity of references is enforced by our validator only, so it must be well tested.
- Queries such as "all workflows that use Gmail" need jsonb operators (rare, admin-only).
- A future format change needs a C# migration function per version, applied on load.
- The structured shape does not extend to nested conditions; if the subject's bounds were lifted we would need a v2 graph format.

## What the product would look like under the rejected options

- **Fully relational:** saving a workflow = delete and reinsert its nodes and params in a transaction; params stored as text and parsed back; the builder JSON converted to rows and back on every request.
- **Generic graph:** the document has `nodes[]` and `edges[]`; the validator must detect cycles, merges, nested conditions and unreachable nodes; the builder must compute layouts. More freedom we are not allowed to use.

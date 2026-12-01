# Decisions

One file per important technical decision: the problem, the options we compared, what we picked and what it costs us. (These are often called "ADRs", Architecture Decision Records; one of our additional features, ENG-ADR, asks for 3 of them.) Once a decision is accepted we do not rewrite it: if we change our mind, we add a new file that replaces it.

| # | Decision | Status | Date |
| --- | --- | --- | --- |
| [01](01-connectors.md) | How we add services (connectors) | Proposed | 2026-12-01 |
| [02](02-workflow-storage.md) | How a workflow is stored | Proposed | 2026-12-01 |
| [03](03-engine.md) | How the engine detects and runs events | Proposed | 2026-12-01 |

Status values: Proposed, Accepted, Rejected, Deprecated, Superseded by NN.

## Writing a new one

1. Copy the closest record, number it `NN-short-name.md` (e.g. `04-auth.md`).
2. Fill every section. "Negative consequences" may not be empty.
3. Open a pull request; the team reviews; set the status to Accepted when merged.
4. Add it to the table above.

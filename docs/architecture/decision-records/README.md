# Decisions

One file per important technical decision: the problem, the options we compared, what we picked and what it costs us. (These are often called "ADRs", Architecture Decision Records; one of our additional features, ENG-ADR, asks for 3 of them.) Once a decision is accepted we do not rewrite it: if we change our mind, we add a new file that replaces it.

| # | Decision | Status | Date |
| --- | --- | --- | --- |
| [01](01-connectors.md) | How we add services (connectors) | Proposed | 2026-12-01 |
| [02](02-workflow-storage.md) | How a workflow is stored | Proposed | 2026-12-01 |
| [03](03-engine.md) | How the engine detects and runs events | Proposed | 2026-12-01 |

Status values: Proposed, Accepted, Rejected, Deprecated, Superseded by NN.

## How to read a decision

| Part | What it says | Why it is there |
| --- | --- | --- |
| **Status** | `Proposed` (written, not yet agreed), `Accepted` (agreed by the team), `Superseded by NN` (replaced) | Required by ENG-ADR: records carry a status |
| **Date** | When the decision was written | Required by ENG-ADR: records are dated |
| **See also** | Where the decision is explained in detail | Navigation only |
| **Why this decision matters** | Why this choice is important enough to be written down (hard to change later, affects everyone) | Required by ENG-ADR: "each saying why it deserved a record" |
| **Context** | The problem we had | |
| **Considered options** | The real alternatives | Required: "real alternatives" |
| **Decision** | What we picked | |
| **Consequences** | What it costs us, not only what it gives | Required: "accepted consequences" |
| **What the product would look like under the rejected options** | Concretely, what changes if we had chosen otherwise | Required: any member must be able to answer this if the evaluator picks a rejected option |

## Writing a new one

1. Copy the closest record, number it `NN-short-name.md` (e.g. `04-auth.md`).
2. Fill every section. "Negative consequences" may not be empty.
3. Open a pull request; the team reviews; set the status to Accepted when merged.
4. Add it to the table above.

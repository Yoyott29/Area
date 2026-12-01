# 01 - How we add services (connectors)

- **Status:** Proposed
- **Date:** 2026-12-01
- **Deciders:** AREA team (Server + Flexible roles)
- **Related:** [area.md section 4](../area.md#4-how-services-actions-and-reactions-are-defined), ENG-EXT

## Why this deserves a record

It decides how every service, action and reaction is added for the rest of the project, what `about.json` is built from, and whether ENG-EXT ("add a connector without touching the engine") can be demonstrated. Changing it later means rewriting every connector.

## Context

We will write 6 services and 12 actions/reactions, by several people in parallel. Each node type needs: a stable id, a description, a parameter schema (for the builder form and save-time validation), a declared list of published keys (for `{{ references }}`), and the code that calls the third-party API. The code part is C# whatever we choose. The question is where the *description* lives.

## Considered options

1. **Static manifest files** (`services/github.json`) loaded at startup, pointing to C# handler classes by name.
2. **Code-first:** C# records for params and outputs, a class per node implementing a common interface, registered with `services.AddNode<T>()`; `about.json` and JSON Schemas generated from the registry.
3. **Database catalogue** filled by an admin screen, handlers looked up by a key column.
4. **Hybrid:** option 2 plus resource files for translated descriptions.

## Decision

Option 2, **code-first registry**, with option 4 as the planned evolution if server-side translation becomes necessary.

- Contracts live in `Area.Abstractions` (`INodeType`, `ITriggerNode`, `IReactionNode`); connectors reference only this project.
- Each connector exposes one `AddXxxConnector()` extension; `Program.cs` calls it. No assembly scanning, no plugin loading.
- `NodeRegistry` checks at startup: unique ids, known service prefix, schema generation works. Fails fast.

## Consequences

**Positive**
- One source of truth: the compiler catches a renamed parameter; outputs declared in `about.json` are exactly what the handler returns.
- ENG-EXT is structural: a new node is one file + one registration line; the engine, validator, database and clients are untouched.
- A single unit test can walk the registry and check every node (description, schema, outputs).

**Negative (accepted)**
- No hot reload: changing a description or adding a node needs a rebuild and a redeploy. Acceptable with Docker Compose.
- Non-developers cannot add or edit a service. Not a need for this project.
- We write ~150 lines of base classes (typed `Reaction<TParams, TOutput>`, schema generation) before the first connector.

## What the product would look like under the rejected options

- **Manifest files:** a `services/` folder of JSON next to the C# classes; a startup check comparing both; bugs when one side is edited alone. Descriptions editable without recompiling.
- **Database catalogue:** an admin page listing services with toggles; seed migrations for every node; `about.json` from SQL. Rejected *for this project* because behaviour still needs code, so we would maintain two catalogues and an admin UI we do not need.

# AREA architecture: how AREAs work

Status: **proposal for the team** (2026-12-01). Answers the jury's questions from the Plan defense:
*"How do the AREAs work?"*, *"What will the architecture be? JSON?"*, *"Config files or something else? Compare solutions."*

Stack (decided): ASP.NET Core 10 minimal API (C#), PostgreSQL, Svelte 5 web client, Flutter Android client, Docker Compose.

Companion files:

- [`explorations/area-format/mvp-bug-triage.json`](../../explorations/area-format/mvp-bug-triage.json): the MVP workflow, as stored.
- [`explorations/area-format/final-bug-triage-4-reactions.json`](../../explorations/area-format/final-bug-triage-4-reactions.json): a workflow with 4 reaction nodes on one path (final defense requirement).
- [`explorations/area-format/workflow.schema.json`](../../explorations/area-format/workflow.schema.json): JSON Schema of a workflow definition (both examples validate against it).
- [`explorations/area-format/about.json`](../../explorations/area-format/about.json): catalogue generated from the node registry.
- Architecture Decision Records (ADRs): [`decision-records/`](decision-records/README.md).

---

## Contents

1. [Vocabulary](#1-vocabulary)
2. [How an AREA works end to end](#2-how-an-area-works-end-to-end)
3. [Global architecture](#3-global-architecture)
4. [How services, actions and reactions are defined: 4 solutions compared](#4-how-services-actions-and-reactions-are-defined)
5. [How a user's AREA is stored](#5-how-a-users-area-is-stored)
6. [Data model](#6-data-model)
7. [Hooks and engine execution model](#7-hooks-and-engine-execution-model)
8. [about.json](#8-aboutjson)
9. [Adding a new service, step by step](#9-adding-a-new-service-step-by-step)
10. [API surface](#10-api-surface)
11. [MVP vs final, and the next defense demo](#11-mvp-vs-final-and-the-next-defense-demo)
12. [Open questions](#12-open-questions)

---

## 1. Vocabulary

Words in **bold** are the subject's own wording. We use them everywhere: code, API, UI, docs.

| Term | Meaning in our product | In code |
| --- | --- | --- |
| **Service** | A third-party platform the user holds an account on (GitHub, Gmail, Discord) or a built-in one (Timer). Offers actions and/or reactions. | `ServiceInfo`, id `github` |
| **Action** | An event that happens inside a service and that we detect: "an issue is opened". | `ITriggerNode`, id `github.issue_opened` |
| **REAction** | A task we perform inside a service in response: "send a Discord message". | `IReactionNode`, id `discord.send_message` |
| **AREA** | The smallest workflow: one action linked to one reaction. | an `Area` row whose definition has 1 trigger + 1 reaction |
| **Workflow** | One action, then several reactions, with at most one condition that splits into two branches. Every AREA is a workflow; we use the same table and the same engine for both. | `Area` + `WorkflowDefinition` |
| **Node** | One box of a workflow. Three kinds: **trigger node** (the action), **condition node** (the "Only if"), **reaction node**. | `NodeDefinition` (instance in a workflow) |
| **Node type** | The reusable definition of a node: its id, parameters, the keys it publishes, its code. `github.issue_opened` is a node type; "the trigger of my bug-triage workflow" is a node. | `INodeType` |
| **Connector** | The code package that implements one service: its node types, its HTTP client, its OAuth settings. | project `Area.Connectors.GitHub` |
| **Trigger** | The node of a workflow that represents the action. Used loosely as "the action part". | node with id `trigger` |
| **Hook** | The background code that detects actions and starts workflows **with nobody logged in**. We have two kinds: polling (we ask the service regularly) and webhook (the service calls us). | `HookScheduler` (BackgroundService) |
| **Event** | One occurrence detected by a hook, with a stable **event key** (e.g. `issue:2381946`) and a payload. | `TriggerEvent` |
| **Run** (execution) | One execution of a workflow for one event. Has a status and a list of steps. Shown to the user as "executions". | `runs` row |
| **Run step** | The execution of one node inside a run: inputs after substitution, output, attempts, error. | `run_steps` row |
| **Key path / reference** | `{{ trigger.title }}` or `{{ archive.file_url }}`: a pointer to a value published by an earlier node. Replaced by data only, never evaluated as code. | `TemplateResolver` |
| **Service connection** (user service token) | The delegated credentials a user gave us for a service (OAuth2 access + refresh token, or a Discord webhook URL). Encrypted at rest. "Subscribing to a service" in the subject = creating a connection. | `user_services` row |
| **Builder** | The web screen where a workflow is assembled. Ours is a 3-step wizard: **When / Only if / Then**. | Svelte route `/areas/new` |
| **Dead letter** | A run that could not finish (retries exhausted or permanent error). Kept, inspectable, replayable. | run with status `dead_letter` |

OIDC vs OAuth2 (the subject insists on it): **OIDC** answers *who the user is* (log in to AREA with Google). **OAuth2** answers *what AREA may do on the user's behalf* (read their GitHub issues). The same provider (Google) can appear in both, but they are two different flows and two different tables (`user_identities` vs `user_services`).

---

## 2. How an AREA works end to end

### The MVP example

> **When** a new issue is opened on `area-team/area` (GitHub)
> **Only if** the issue has the label `bug`
> **Then** post an alert on Discord **and** mail the tech lead (Gmail)
> **Otherwise** post a simple "new issue" message on Discord.

That is 1 trigger, 1 condition and 3 reaction nodes (2 on the "then" branch, 1 on the "else" branch). It satisfies the MVP requirement "a trigger, at least two reactions, and one condition".

### The story in 8 steps

1. **Connect services (once).** In the web client, the user clicks *Connect GitHub*. The server redirects to GitHub's OAuth2 consent page; GitHub redirects back to our server with a code; the server exchanges it for an access token and a refresh token, **encrypts them** and stores them in `user_services`. Same for Gmail. For Discord the user pastes a channel webhook URL (also stored encrypted).
2. **Discover the catalogue.** The builder reads `GET /about.json`: the list of services, their actions and reactions, their parameters (as JSON Schema) and the keys each one publishes. Nothing is hard-coded in the clients.
3. **Build the workflow.** Wizard step *When*: pick `GitHub > New issue`, fill `repository`. Step *Only if*: pick `{{trigger.labels}}`, `contains`, `bug`. Step *Then* / *Otherwise*: add reactions and fill their fields; inserting a variable (`{{trigger.title}}`) is done by a picker that only proposes keys published by earlier nodes.
4. **Save and validate.** The client sends the workflow as JSON (`POST /api/areas`). The server validates it (structure, node types, parameters, references, connected services) and stores it as one `jsonb` document. Invalid workflows are rejected with a list of errors pointing to the faulty field, so nothing broken is ever stored.
5. **Detect (hook).** A background service, the `HookScheduler`, wakes up every few seconds and picks the enabled workflows whose `next_poll_at` is due. For ours it calls GitHub (`GET /repos/area-team/area/issues`) with the user's token. Each new issue becomes an **event** with a stable key (`issue:<github id>`).
6. **Deduplicate.** In one database transaction the scheduler inserts the event key into `seen_events` (unique on `area_id, event_key`) and creates a `runs` row in status `queued`. If the key already exists, the insert does nothing and no run is created: **the same issue can never trigger twice**, even after a restart or a crash.
7. **Execute.** The `RunWorker` (another background service) claims the queued run and walks the nodes in order: evaluate the condition with the trigger's data, choose the branch, then for each reaction substitute the `{{...}}` references and call the connector (`discord.send_message`, `gmail.send_mail`). Each node is recorded as a `run_steps` row (input, output, status, attempts). Transient failures are retried with growing delays; a reaction already marked succeeded is never executed again.
8. **Show.** Web and mobile clients read `GET /api/areas/{id}/runs`: "12:03 - succeeded - branch *then* - Discord ok, Gmail ok". Mobile can enable/disable the workflow; it does not build workflows (subject: builder is web only).

### Sequence diagram

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant W as Web client (Svelte)
    participant API as Area.Api
    participant DB as PostgreSQL
    participant H as HookScheduler (BackgroundService)
    participant R as RunWorker (BackgroundService)
    participant GH as GitHub API
    participant DC as Discord webhook
    participant GM as Gmail API
    participant M as Mobile client (Flutter)

    rect rgb(235, 242, 255)
    note over U,GH: 1. Connect services (once per service)
    U->>W: Click "Connect GitHub"
    W->>API: GET /api/services/github/connect
    API-->>W: 302 to github.com/login/oauth/authorize (state, PKCE)
    U->>GH: Consent
    GH->>API: GET /api/services/github/callback?code&state
    API->>GH: Exchange code for tokens
    API->>DB: INSERT user_services (tokens encrypted with AES-GCM)
    end

    rect rgb(240, 255, 240)
    note over U,DB: 2-4. Build and save the workflow
    W->>API: GET /about.json
    API-->>W: services, actions, reactions, params schema, outputs
    U->>W: When / Only if / Then wizard
    W->>API: POST /api/areas { name, definition }
    API->>API: Validate (schema, node types, params, references, connections)
    API->>DB: INSERT areas (definition jsonb, next_poll_at = now)
    API-->>W: 201 Created
    end

    rect rgb(255, 248, 235)
    note over H,GH: 5-6. Hook detects, dedup (nobody is logged in)
    loop every 5 s
        H->>DB: SELECT due areas FOR UPDATE SKIP LOCKED
        H->>GH: GET /repos/area-team/area/issues (If-None-Match: etag)
        GH-->>H: issue #42 "Crash on login", labels [bug]
        H->>DB: BEGIN, INSERT seen_events ON CONFLICT DO NOTHING, INSERT runs (queued), UPDATE cursor, COMMIT
    end
    end

    rect rgb(255, 240, 245)
    note over R,GM: 7. Execute the run
    R->>DB: Claim queued run
    R->>R: Condition labels contains "bug" = true, branch "then"
    R->>DC: POST message "[BUG] #42 Crash on login"
    R->>DB: run_steps alert_discord succeeded
    R->>GM: users.messages.send
    R->>DB: run_steps mail_lead succeeded, run succeeded
    end

    note over W,M: 8. Display
    M->>API: GET /api/areas/{id}/runs
    API-->>M: [ { status: succeeded, branch: then, steps: [...] } ]
```

---

## 3. Global architecture

### Three tiers

| Tier | What | Rule |
| --- | --- | --- |
| **Presentation** | Svelte 5 web client (builder, services, runs), Flutter Android client (list, enable/disable, runs) | No business logic. Everything they show comes from the API or `about.json`. |
| **Application** | ASP.NET Core 10 process: HTTP API **and** the engine (hook scheduler + run worker as `BackgroundService`s), connectors | All rules live here: validation, execution, retries, security. |
| **Data** | PostgreSQL | Source of truth, including the work queue (queued runs). No broker. |

For the MVP the API and the engine run in **one process / one container** (simpler to deploy and debug). The engine only talks to the database and to connectors, never to HTTP request objects, so it can be moved into a separate `Area.Worker` host later without code changes (useful if we ever pick ENG-ASYNC or SYS-K8S). Running several instances is safe because claims use `FOR UPDATE SKIP LOCKED`.

### Component diagram

```mermaid
flowchart LR
    subgraph Clients["Presentation"]
        WEB["Web client<br/>Svelte 5 + Vite<br/>:8081"]
        MOB["Mobile client<br/>Flutter (.apk)"]
    end

    subgraph Server["Application: Area.Api container :8080"]
        direction TB
        EP["HTTP endpoints<br/>(minimal API, OpenAPI, Scalar UI)"]
        AUTH["Auth<br/>local + OIDC, JWT"]
        OAUTH["Service connections<br/>OAuth2 + token store"]
        VAL["Workflow validator<br/>+ template references"]
        REG["Node registry<br/>(built at startup)"]
        ABOUT["about.json generator"]
        subgraph Engine["Engine (BackgroundServices)"]
            HS["HookScheduler<br/>polls due triggers"]
            RW["RunWorker<br/>executes runs, retries"]
        end
        subgraph Connectors["Connectors (one project each)"]
            C1["Timer"]
            C2["GitHub"]
            C3["Discord"]
            C4["Gmail"]
            C5["Drive / Calendar (final)"]
        end
        CRYPTO["Token encryption<br/>AES-GCM, key from env"]
    end

    DB[("PostgreSQL<br/>users, user_services,<br/>areas (jsonb), runs,<br/>run_steps, seen_events")]

    subgraph External["Third-party APIs"]
        GHAPI["GitHub REST"]
        DCAPI["Discord webhooks"]
        GAPI["Google APIs<br/>(Gmail, Drive, Calendar)"]
        IDP["OIDC provider<br/>(Google)"]
    end

    WEB -- "REST + JSON" --> EP
    MOB -- "REST + JSON" --> EP
    EP --> AUTH & OAUTH & VAL & ABOUT
    VAL --> REG
    ABOUT --> REG
    HS --> REG
    RW --> REG
    REG -. "resolves node types" .-> Connectors
    OAUTH --> CRYPTO
    EP & HS & RW & OAUTH --> DB
    C2 --> GHAPI
    C3 --> DCAPI
    C4 & C5 --> GAPI
    AUTH --> IDP
```

### .NET solution layout

```
server/
  Area.sln
  src/
    Area.Abstractions/        <- the connector SDK: INodeType, ITriggerNode, IReactionNode,
                                 contexts, exceptions, ServiceInfo. No dependencies.
    Area.Core/
      Workflows/              <- WorkflowDefinition records, WorkflowValidator
      Templating/             <- TemplateResolver ({{ path }} parsing, substitution)
      Registry/               <- NodeRegistry, AddNode<T>() extension, startup checks
      Engine/                 <- HookScheduler, RunWorker, RunExecutor, RetryPolicy,
                                 ConditionEvaluator, ErrorClassifier
      Catalog/                <- AboutJsonBuilder (about.json + JSON Schemas from registry)
    Area.Infrastructure/      <- EF Core DbContext + migrations, repositories,
                                 TokenProtector (AES-GCM), OAuth2 client, ConnectionAccessor
    Area.Connectors.Timer/
    Area.Connectors.GitHub/
    Area.Connectors.Discord/
    Area.Connectors.Google/   <- Gmail, Drive, Calendar share one OAuth2 client
    Area.Api/                 <- Program.cs (composition root), endpoints, auth,
                                 hosts the engine BackgroundServices, OpenAPI
  tests/
    Area.Core.Tests/          <- validator, templating, condition, retry policy (pure, fast)
    Area.Engine.Tests/        <- RunExecutor with fake nodes (FakeReaction that fails N times)
    Area.Connectors.Tests/    <- each connector against a fake HttpMessageHandler
    Area.Api.Tests/           <- WebApplicationFactory + Testcontainers PostgreSQL,
                                 OpenAPI contract test, dedup race test
```

Dependency rules (checked by project references, so the compiler enforces them):

```mermaid
flowchart BT
    ABS["Area.Abstractions"]
    CORE["Area.Core"] --> ABS
    CONN["Area.Connectors.*"] --> ABS
    INFRA["Area.Infrastructure"] --> CORE
    API["Area.Api"] --> CORE & INFRA & CONN
```

- **Connectors only reference `Area.Abstractions`.** A connector cannot touch the engine, the database or another connector. This is what makes ENG-EXT true by construction.
- **`Area.Core` does not know any connector.** It sees node types only through the registry.
- **`Area.Api` is the only place that knows everything** (composition root): one line per connector in `Program.cs`.

---

## 4. How services, actions and reactions are defined

The question: where does the list of services / actions / reactions live, with their parameters and outputs, and how is it linked to the code that runs them? Whatever we choose, **the behaviour (calling GitHub) is always C# code**: no option avoids writing a handler. The options differ on where the **description** lives.

### Option A: static manifest files + C# handlers

```
services/github.json         # or .yaml
```
```json
{
  "name": "github", "auth": "oauth2",
  "actions": [{
    "name": "issue_opened", "handler": "GitHubIssueOpened",
    "params":  { "repository": { "type": "string", "required": true } },
    "outputs": { "title": "string", "labels": "array<string>" }
  }]
}
```
At startup the server reads the files, finds each `handler` class by name, and serves `about.json` from the files.

### Option B: code-first registry (C# types are the source of truth)

```csharp
public sealed record IssueOpenedParams(
    [property: Description("owner/name"), RegularExpression(@"^[\w.-]+/[\w.-]+$")] string Repository);

public sealed record IssueOpenedOutput(int Number, string Title, string Body, string Url,
    string Author, string[] Labels, string CreatedAt);

public sealed class IssueOpenedTrigger : Trigger<IssueOpenedParams, IssueOpenedOutput>
{
    public override string Type => "github.issue_opened";
    public override string Description => "Fires when a new issue is opened in a repository.";
    // PollAsync(...) implementation
}

// registration, in the connector
services.AddNode<IssueOpenedTrigger>();
```
At startup, DI builds the `NodeRegistry`. `about.json`, the parameter JSON Schemas (via .NET's `JsonSchemaExporter`) and the list of published keys are **generated** from the registered types.

### Option C: everything in the database (admin-defined)

Tables `services`, `node_types`, `node_params`, `node_outputs`, filled by an admin screen or seed scripts. `about.json` is a query. The code still needs a handler per node type, looked up by a `handler_key` column.

### Option D: hybrid (code-first + resource files for text)

Option B for everything structural (ids, params, outputs, code), plus `.resx` / JSON resource files for human text (descriptions in FR/EN), looked up by node type id.

### Comparison

| Criterion | A. Manifest files | B. Code-first | C. Database | D. Hybrid (B + text files) |
| --- | --- | --- | --- | --- |
| **Add a connector** | Write JSON + C# class; two places to keep in sync | Write C# classes + 1 registration line | Insert rows + write C# class + deploy both | Same as B + translation entries |
| **Type safety** | None between JSON and C#: a renamed param breaks at runtime | Compiler checks params and outputs; handler gets a typed record | None; rows and code drift silently | Same as B |
| **about.json generation** | Easy (serve the files) | Generated from the registry | Generated by query | Generated from registry + texts |
| **Save-time validation** | Needs a custom mini-schema language | JSON Schema generated from the record + `[Required]`, regex; custom `Validate()` for the rest | Custom language in rows | Same as B |
| **Outputs declared for references** | Declared by hand, can lie | Derived from the output record, cannot lie: the handler must return that type | Declared by hand | Same as B |
| **Hot reload** | Descriptions yes; new behaviour no (code) | No, rebuild + restart (fine for us) | Metadata yes; behaviour no | Texts yes, rest no |
| **Maintainability** | Two sources of truth | One source of truth | Two sources of truth + migrations of the catalogue | One source of truth for structure |
| **Testability** | Must test file/code consistency | One unit test can enumerate the registry and check every node | Needs a DB to test the catalogue | Same as B |
| **ENG-EXT "no second hard-coded catalogue"** | The manifest is a second catalogue next to the code | Yes: the code is the only catalogue | DB is a second catalogue | Yes |
| **Effort for us (4 students, 3 weeks)** | Medium | Low-medium: ~200 lines of base classes once | High (admin UI, seeds) | B + small |

### Recommendation: B now, D when we translate descriptions

**Code-first registry** (see [decision 01](decision-records/01-connectors.md)).

- The behaviour has to be C# anyway, so putting the description next to it gives **one source of truth**. With A or C, the day someone renames `repository` to `repo` in one place only, the workflow saves fine and crashes at 3 a.m. in the hook.
- It matches ENG-EXT word for word: *"Node implementations respect a common, documented interface covering validation and execution"* (`INodeType` + `Validate` + `ExecuteAsync`/`PollAsync`), *"register at start up ... no dynamic loading"* (`AddNode<T>()` in DI, no plugin DLL loading), *"adding the last node type did not change the engine: its commit touches only the new node and its registration"* (a new file + one line), *"appears in about.json without a second hard-coded catalogue"* (generated).
- Declared outputs come from a C# record, so the save-time check "references outside the declaration are rejected" is reliable.
- Cost we accept: adding or editing a node needs a rebuild and redeploy (no hot reload). For a school project deployed with Docker Compose, that is a non-issue.
- Translations: clients already need FR/EN. Short term, clients translate catalogue entries with keys derived from the node type id (`node.github.issue_opened.description`) and fall back to the English `description` from `about.json`. If that becomes painful, move to D (server-side `.resx`, `Accept-Language`).

---

## 5. How a user's AREA is stored

### Three ways to store a workflow

| | Fully relational | **jsonb definition** | Hybrid (recommended) |
| --- | --- | --- | --- |
| Shape | `areas`, `area_nodes(area_id, position, branch, type)`, `area_node_params(node_id, key, value)` | `areas.definition jsonb` holds the whole graph | `definition jsonb` for the graph + real columns for what the scheduler queries (`enabled`, `trigger_type`, `next_poll_at`, `trigger_state`) |
| Save a workflow | Many inserts, delete/reinsert on edit | One row | One row |
| Params of different shapes per node type | EAV table (`key`, `value text`): ugly, untyped | Natural (JSON object) | Natural |
| Validation | Spread across constraints and code | One validator on one document | One validator on one document |
| Versioning / export | Hard | `schemaVersion` field; export = copy the JSON | Same |
| Query "which areas poll GitHub now?" | Join | jsonb query, harder to index | Indexed columns |
| Referential integrity inside the graph | FKs | App-level (validator) | App-level (validator) |
| Same format as the API body | No, mapping layer | Yes | Yes |

Recommendation: **hybrid** (see [decision 02](decision-records/02-workflow-storage.md)). The graph is small (≤ ~25 nodes), always loaded and saved as a whole, never queried node by node: a document is the right fit. What the scheduler and the UI filter on becomes real columns. Executions (`runs`, `run_steps`) are fully relational because we query them a lot and need the uniqueness constraints.

### The workflow format (schemaVersion 1)

The subject bounds the shape: linear chain, at most one condition, two branches, no nesting, no merge. Instead of a generic graph (`nodes` + `edges`) that we would then have to check for cycles, merges and nesting, **the format makes invalid shapes impossible to write**:

```
trigger -> steps[] -> condition? -> then[] | else[]
```

```json
{
  "schemaVersion": 1,
  "trigger":   { "id": "trigger", "type": "<service>.<action>", "params": { } },
  "steps":     [ { "id": "...", "type": "<service>.<reaction>", "params": { } } ],
  "condition": { "id": "...", "type": "core.condition",
                 "params": { "left": "{{ ref }}", "operator": "contains", "right": "..." } },
  "then":      [ /* reaction nodes */ ],
  "else":      [ /* reaction nodes */ ]
}
```

| Rule | How it is enforced |
| --- | --- |
| Exactly one trigger, first | `trigger` is a single object, id `trigger` (schema) |
| Normal chain is linear | `steps` is an array (schema) |
| At most one condition, not nested | `condition` is a single optional object; `then`/`else` items are reaction nodes only (schema) |
| Condition has two successors | `condition` requires `then` and `else` (schema `dependentRequired`) |
| Branches end the workflow, never merge | Nothing exists after `then`/`else` (schema) |
| No condition and a single reaction is valid | `steps` with 1 item, no condition (schema) |
| No structural maximum of 4 | Arrays are unbounded except a sanity limit of 20 per list (configurable) |
| **Empty branch is valid** (our decision) | `then: []` or `else: []` means "do nothing, end the run as succeeded" |
| At least one reaction somewhere | Without condition, `steps` must be non-empty (schema); with condition, checked by the validator |
| Node ids unique | Validator |

Full MVP example: [`explorations/area-format/mvp-bug-triage.json`](../../explorations/area-format/mvp-bug-triage.json). The API body wraps it:

```json
POST /api/areas
{
  "name": "Bug triage",
  "enabled": true,
  "definition": {
    "schemaVersion": 1,
    "trigger": {
      "id": "trigger",
      "type": "github.issue_opened",
      "params": { "repository": "area-team/area" }
    },
    "steps": [],
    "condition": {
      "id": "is_bug",
      "type": "core.condition",
      "params": { "left": "{{trigger.labels}}", "operator": "contains", "right": "bug" }
    },
    "then": [
      { "id": "alert_discord", "type": "discord.send_message",
        "params": { "content": "[BUG] #{{trigger.number}} {{trigger.title}} (opened by {{trigger.author}})\n{{trigger.url}}" } },
      { "id": "mail_lead", "type": "gmail.send_mail",
        "params": { "to": "lead@example.com", "subject": "[BUG] {{trigger.title}}",
                    "body": "A bug was reported by {{trigger.author}}.\n\n{{trigger.body}}\n\nOpen it: {{trigger.url}}" } }
    ],
    "else": [
      { "id": "info_discord", "type": "discord.send_message",
        "params": { "content": "New issue #{{trigger.number}}: {{trigger.title}}\n{{trigger.url}}" } }
    ]
  }
}
```

The final-defense example with **4 reactions on one path** and data passed **from a reaction to the next** (`{{archive.file_url}}` produced by Drive, used by Discord and Gmail) is in [`explorations/area-format/final-bug-triage-4-reactions.json`](../../explorations/area-format/final-bug-triage-4-reactions.json).

### Data between nodes (templating)

- Syntax: `{{ nodeId.key }}`, regex `\{\{\s*([a-z][a-z0-9_]*(\.[A-Za-z0-9_]+)+)\s*\}\}`. `trigger` is the id of the trigger node. Outputs are flat in v1 (no `trigger.user.login`).
- Each node type **declares** the keys it publishes (its output record, listed in `about.json` as `outputs`).
- **Save time:** every reference must point to a node that runs *before* the current one *on the same path* (a node in `then` cannot reference a node in `else`), and to a key that node declares. Otherwise: `422` with `{ "code": "unknown_reference", "path": "/then/1/params/subject" }`.
- **Runtime, missing value** (declared but null at runtime, e.g. an issue without body): replaced by an empty string and a warning is stored in the run step. If a parameter that is **required** by the node becomes empty after substitution, the step fails with the permanent error `missing_value` (no retry). Same input always gives the same result: deterministic.
- **Rendering:** strings as-is, numbers/booleans with invariant culture, arrays of strings joined with `", "`, other values as compact JSON.
- **Data only, never code:** single pass, plain string replacement. A value that itself contains `{{...}}` (an issue titled `{{trigger.body}}`) is inserted literally and **not** expanded again. No expression language, no `eval`. Escaping for the target format (HTML mail, Markdown) is the reaction's job.
- **Condition:** `left` is exactly one reference; `right` a literal. String comparisons are case-insensitive (ordinal). `contains` on an array means "has an element equal to"; on a string, "has a substring". `greater_than`/`less_than` parse both sides as numbers, otherwise the condition is `false` and a warning is recorded. The condition is recorded as a run step with output `{ "result": true }`, so the history shows which branch ran.

### Validation approach (two layers)

1. **Structural:** [`workflow.schema.json`](../../explorations/area-format/workflow.schema.json) (JSON Schema 2020-12). The server applies it by deserializing into C# records (`WorkflowDefinition`) with `JsonSerializerOptions { UnmappedMemberHandling = Disallow }` plus checks equivalent to the schema; the same schema file is published for the web client so the builder can check before sending. (Optional: validate with the `JsonSchema.Net` package in a CI test that runs both examples against the schema, so the file never drifts.)
2. **Semantic, in C#** (`WorkflowValidator`), returning all errors at once:
   - node types exist in the registry and are of the right kind (trigger in `trigger`, reactions elsewhere);
   - `params` valid against the node type: generated JSON Schema + the node's own `Validate()` (e.g. "repository must be owner/name");
   - references valid (see above);
   - ids unique, at least one reaction;
   - the user has a connection for every service used (`missing_connection: gmail`).

Error format (codes are translated by the clients, FR/EN):

```json
HTTP 422
{
  "type": "https://area.local/errors/invalid-workflow",
  "title": "The workflow is invalid",
  "errors": [
    { "code": "unknown_reference", "path": "/then/1/params/subject",
      "message": "'trigger.titel' is not published by github.issue_opened", "args": { "ref": "trigger.titel" } },
    { "code": "missing_connection", "path": "/then/1", "message": "Connect Gmail first", "args": { "service": "gmail" } }
  ]
}
```

Versioning: `schemaVersion` is stored in the document. A future v2 gets a C# migration function `v1 -> v2` applied when loading; old documents keep working.

---

## 6. Data model

> Plain-language version, with a step-by-step example and the SQL: **[database.md](database.md)**.

```mermaid
erDiagram
    users ||--o{ user_identities : "logs in with (OIDC)"
    users ||--o{ user_services : "connects (OAuth2)"
    users ||--o{ areas : owns
    areas ||--o{ runs : "has executions"
    areas ||--o{ seen_events : "remembers"
    runs ||--o{ run_steps : "contains"

    users {
        uuid id PK
        text email UK
        text password_hash "null if OIDC only"
        timestamptz email_confirmed_at
        text locale "fr or en"
        timestamptz created_at
    }
    user_identities {
        uuid id PK
        uuid user_id FK
        text provider "google"
        text subject "OIDC sub, UK with provider"
    }
    user_services {
        uuid id PK
        uuid user_id FK
        text service_id "github, gmail, discord"
        text external_account "login or email shown in UI"
        bytea access_token_enc "AES-GCM"
        bytea refresh_token_enc "AES-GCM, nullable"
        timestamptz expires_at
        text scopes
        text status "active, needs_reconnect"
        int key_version "for key rotation"
    }
    areas {
        uuid id PK
        uuid user_id FK
        text name
        bool enabled
        jsonb definition "workflow document"
        int definition_version "incremented on each edit"
        text trigger_type "copied from definition, indexed"
        int poll_interval_seconds
        timestamptz next_poll_at "indexed"
        jsonb trigger_state "poll cursor, e.g. etag, last issue number"
        timestamptz created_at
    }
    runs {
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb definition_snapshot "definition used by this run"
        jsonb trigger_output "event payload"
        text status "queued, running, waiting_retry, succeeded, dead_letter"
        text branch "then, else, null"
        timestamptz next_attempt_at
        text error_code
        timestamptz created_at
        timestamptz finished_at
    }
    run_steps {
        uuid id PK
        uuid run_id FK
        text node_id "UK with run_id"
        text node_type
        text status "running, succeeded, failed, unknown"
        int attempts
        text idempotency_key "run_id:node_id, UK"
        jsonb input "params after substitution"
        jsonb output "published keys"
        text error_code
        text error_message
        timestamptz started_at
        timestamptz finished_at
    }
    seen_events {
        uuid area_id PK
        text event_key PK
        timestamptz seen_at
    }
```

Not shown: `email_confirmations`, `refresh_tokens` (app sessions), `oauth_states` (pending OAuth2 `state` + PKCE verifier, short-lived). They are plain auth tables.

### Key choices

- **`seen_events (area_id, event_key)` primary key = deduplication.** The database, not our code, guarantees that an event is accepted once. Two scheduler instances racing on the same issue: one insert wins, the other gets 0 rows and stops. We test exactly that race (planned spike in [persistence.md](../tech/persistence.md)).
- **Seen events and runs are created in the same transaction.** Either both exist or neither: no "seen but never run", no "run twice".
- **Why `seen_events` separate from `runs`?** (1) The first poll after activation marks existing issues as seen **without** creating runs (otherwise enabling a workflow on a repo with 30 open issues fires 30 times). (2) We can delete old runs (history retention) without forgetting which events were seen.
- **`definition_snapshot` in `runs`:** editing a workflow while a run waits for a retry must not change what that run does. Replay uses the snapshot.
- **Tokens:** encrypted with AES-GCM (`System.Security.Cryptography.AesGcm`), key from the environment (`AREA_TOKEN_KEY`, never in the repo or the database), `key_version` for rotation (SEC-CRYPTO). The Discord webhook URL is a credential too, so it lives here, not in the workflow JSON.
- **Indexes:** `areas (next_poll_at) WHERE enabled`, `runs (status, next_attempt_at)`, `runs (area_id, created_at DESC)`.

### Idempotency in one paragraph (ENG-RETRY)

Three layers protect against duplicate side effects: (1) **event level**: `seen_events` primary key, one run per event; (2) **step level**: `run_steps (run_id, node_id)` is unique and a step in status `succeeded` is never executed again, by retries or by a replay; (3) **external call level**: each reaction receives an `IdempotencyKey = "{runId}:{nodeId}"`; when the outcome of a call is unknown (timeout after sending), the engine asks the reaction "did this key already produce an effect?" before retrying, or refuses to retry blindly (section 7).

---

## 7. Hooks and engine execution model

### Polling vs webhooks

| | Polling (we ask) | Webhook (service calls us) |
| --- | --- | --- |
| Works on a laptop with Docker Compose | Yes | No: needs a public HTTPS URL (tunnel) |
| Latency | Poll interval (30-60 s) | Seconds |
| API quota | Costs calls (GitHub: 5000/h per user, 304 responses with ETag are free) | Free |
| Lost events if we are down | No, the next poll catches up (cursor) | Yes, unless the service retries |
| Services supporting it | All with a list API | GitHub yes, Gmail via Pub/Sub (complex), Discord no |
| Security | Outbound calls only | Must verify signatures (GitHub HMAC `X-Hub-Signature-256`) |

Decision ([decision 03](decision-records/03-engine.md)): **polling for every trigger**. Webhooks are an optional final-product addition for GitHub; they would feed the **same** pipeline (event key -> `seen_events` -> run), so the dedup and engine are unchanged.

### Per-trigger interval

Each trigger type declares `DefaultPollInterval` (Timer: aligned on its own ticks, GitHub: 30 s, Gmail: 60 s). Stored per area in `poll_interval_seconds`, with a server-wide minimum (config `Hooks:MinPollIntervalSeconds = 15`) to protect quotas. After each poll: `next_poll_at = now + interval`. On a `429` / rate-limit response: `next_poll_at = Retry-After` (or reset time).

### Trigger cursors

A trigger returns new events **and** a new cursor, stored in `areas.trigger_state`:

| Trigger | Cursor | Event key |
| --- | --- | --- |
| `timer.every_x_minutes` | last tick time | `tick:<unix time of the tick>` |
| `github.issue_opened` | `{ etag, last_issue_number }` | `issue:<github issue id>` (pull requests filtered out) |
| `gmail.new_mail` | Gmail `historyId` | `mail:<message id>` |

The cursor is the efficiency mechanism; `seen_events` is the correctness mechanism. If a cursor bug returns an old issue again, the unique key still stops it.

### Two BackgroundServices, the database as the queue

```mermaid
flowchart LR
    subgraph HookScheduler["HookScheduler (BackgroundService, tick 5 s)"]
        A["SELECT areas WHERE enabled<br/>AND next_poll_at is due<br/>LIMIT 20 FOR UPDATE SKIP LOCKED"] --> B["trigger.PollAsync(params, cursor)"]
        B --> C["BEGIN<br/>INSERT seen_events ON CONFLICT DO NOTHING<br/>if inserted: INSERT runs (queued)<br/>UPDATE trigger_state, next_poll_at<br/>COMMIT"]
    end
    C -- "in-memory Channel wake-up (optional)" --> D
    subgraph RunWorker["RunWorker (BackgroundService, N parallel)"]
        D["Claim: UPDATE runs SET status = running<br/>WHERE status = queued<br/>OR (status = waiting_retry AND next_attempt_at is due)<br/>FOR UPDATE SKIP LOCKED"] --> E["RunExecutor walks the nodes"]
    end
```

- The **database is the queue**: a queued run survives a restart. ENG-RETRY says *retries do not require a broker*: we have none.
- An in-memory `Channel<Guid>` only wakes the worker immediately when a run is created; if the process restarts, the worker finds the run by polling the table every 2 s anyway.
- A per-call timeout (config `Engine:NodeTimeoutSeconds = 15`) bounds every third-party call, so one slow API cannot block the worker forever.
- Worker parallelism is configuration (`Engine:MaxParallelRuns = 4`).

### Executing one run

```csharp
// RunExecutor, simplified
foreach (var node in definition.PathFor(branch))          // trigger output already in context
{
    var step = await steps.GetOrCreate(run.Id, node.Id);  // unique (run_id, node_id)
    if (step.Status == StepStatus.Succeeded)              // retry or replay: never redo
    {
        context.Publish(node.Id, step.Output);
        continue;
    }
    var input = templates.Resolve(node.Params, context);  // data only, deterministic
    try
    {
        var output = await registry.Reaction(node.Type)
            .ExecuteAsync(new ReactionContext(run.UserId, $"{run.Id}:{node.Id}", input, connections), ct);
        await steps.MarkSucceeded(step, input, output);
        context.Publish(node.Id, output);
    }
    catch (Exception ex)
    {
        var kind = errors.Classify(ex);                   // Transient, Permanent, Unknown
        await steps.MarkFailed(step, input, ex, kind);
        await runs.ScheduleRetryOrDeadLetter(run, kind, retryPolicy);
        return;                                           // stop: later nodes do not run
    }
}
await runs.MarkSucceeded(run);
```

### Failure semantics

| What happens | Classified as | Engine behaviour |
| --- | --- | --- |
| Network error before sending, DNS, connection refused | Transient | Retry |
| HTTP 5xx, 408 | Transient | Retry |
| HTTP 429 | Transient | Retry no earlier than `Retry-After` (counts as an attempt) |
| HTTP 400/404/422, invalid params, `missing_value` | Permanent | Dead letter immediately |
| 401 and token refresh fails (`invalid_grant`) | Permanent | Dead letter, connection marked `needs_reconnect`, UI shows "Reconnect GitHub" |
| Timeout **after** the request was sent | Unknown outcome | If the reaction implements `IIdempotentReaction`: ask it, then skip or retry. Otherwise dead letter: we refuse to risk a second email |

- **Retry policy (configuration, stated before the evaluator provokes a failure):** `Engine:Retry:MaxAttempts = 4`, `BaseDelaySeconds = 5`, `Factor = 3`, jitter ±20% -> waits of about 5 s, 15 s, 45 s. The run goes to `waiting_retry` with `next_attempt_at`; the worker thread is free meanwhile (no `Thread.Sleep`).
- **A failed step stops the run.** Earlier successful steps are **not** rolled back (we cannot "unsend" a Discord message); this is documented and visible in the run history.
- **Dead letter store** = runs with status `dead_letter` + their steps (input, error). `GET /api/runs?status=dead_letter` lists them; `POST /api/runs/{id}/replay` sets the run back to `queued`: succeeded steps are skipped, the failed step runs again with the **same** idempotency key. Demo: break the Discord webhook URL, watch 4 attempts, fix the URL, replay, the run succeeds and the Gmail step (already done) is not sent twice.
- **Unknown outcome, the honest part.** Few APIs accept an idempotency key (GitHub, Discord webhooks and Gmail do not). So reactions can implement:

```csharp
public interface IIdempotentReaction
{
    // Return the previous output if an effect with this key already exists, else null.
    Task<JsonObject?> FindPreviousEffectAsync(ReactionContext ctx, CancellationToken ct);
}
```

  - `gmail.send_mail` sets `Message-ID: <{runId}.{nodeId}@area>` and searches `rfc822msgid:` in Sent before retrying.
  - `github.create_issue` writes `<!-- area:{key} -->` in the body and searches for it.
  - `discord.send_message` cannot check: on unknown outcome it is dead-lettered, a human decides to replay.

How retry, persistence and idempotency depend on each other (an ENG-RETRY criterion): retries are only safe because step results are **persisted before** moving on, and replays are only safe because succeeded steps are **skipped by their persisted status** and the remaining step reuses a **persisted, deterministic** idempotency key.

### Run lifecycle

```mermaid
stateDiagram-v2
    [*] --> queued: event accepted (seen_events insert)
    queued --> running: worker claims
    running --> succeeded: all nodes of the path done
    running --> waiting_retry: transient error, attempts left
    waiting_retry --> running: next_attempt_at reached
    running --> dead_letter: permanent, unknown outcome, or attempts exhausted
    dead_letter --> queued: user replays (succeeded steps skipped)
    succeeded --> [*]
```

If the process crashes while a run is `running`, a startup sweep moves runs stuck in `running` for more than `NodeTimeout x 2` back to `waiting_retry`; their `running` step is treated as **unknown outcome** (same rule as above).

### Why this is realistic for 4 students

Two `BackgroundService` classes, SQL with `SKIP LOCKED`, one retry policy class, no broker, no Hangfire/Quartz to learn. Everything is testable with a fake node that fails N times and a real PostgreSQL in Testcontainers.

---

## 8. about.json

### What the subject requires

The current subject does **not** impose a format: *"the application server exposes a machine-readable description of the Services, Actions and REActions ... enough information for clients to discover their identifiers, descriptions and parameters ... The exact schema is part of the group's modelling work. It must be documented, versionable and consistent with what the clients actually offer."* ENG-EXT adds that a new action/reaction must appear in `about.json` *"without a second hard-coded catalogue nor a change to the payload shape"*.

### Our format

We keep the historical AREA shape (`client.host`, `server.current_time`, `server.services[].actions[]/reactions[]` with `name` + `description`, already served by our [API exploration](../../explorations/api/Program.cs)) and **extend** it with what our builder needs:

| Field | Why |
| --- | --- |
| `server.about_version` | Versionable (subject). Additive changes keep the version; breaking ones bump it. |
| `services[].auth` | `none`, `oauth2`, `webhook_url`: the client knows which "Connect" button to show |
| `actions[].type` / `reactions[].type` | Stable id used in workflow definitions (`github.issue_opened`). `name` stays the short name. |
| `params` | JSON Schema of the parameters, generated from the C# record. The builder renders the form from it. |
| `outputs` | Keys published by the node: the variable picker uses them, the server validates references against them. |
| `default_poll_interval_seconds` | Shown in the UI ("checked every 30 s") |
| `server.conditions` | Operators of the condition node |

Excerpt (full file: [`explorations/area-format/about.json`](../../explorations/area-format/about.json)):

```json
{
  "client": { "host": "172.18.0.1" },
  "server": {
    "current_time": 1796119200,
    "about_version": 1,
    "conditions": { "type": "core.condition", "operators": ["equals", "contains", "..."] },
    "services": [
      {
        "name": "github",
        "display_name": "GitHub",
        "auth": "oauth2",
        "actions": [
          {
            "name": "issue_opened",
            "type": "github.issue_opened",
            "description": "Fires when a new issue is opened in a repository.",
            "default_poll_interval_seconds": 30,
            "params": {
              "type": "object",
              "required": ["repository"],
              "properties": { "repository": { "type": "string", "pattern": "^[\\w.-]+/[\\w.-]+$", "description": "owner/name" } }
            },
            "outputs": [
              { "key": "number", "type": "integer", "description": "Issue number" },
              { "key": "title", "type": "string", "description": "Issue title" },
              { "key": "labels", "type": "array<string>", "description": "Label names" }
            ]
          }
        ],
        "reactions": [
          { "name": "create_issue", "type": "github.create_issue", "description": "Creates an issue in a repository.", "params": { "...": "..." }, "outputs": [ "..." ] }
        ]
      }
    ]
  }
}
```

### How it is generated

```csharp
app.MapGet("/about.json", (HttpContext http, INodeRegistry registry, TimeProvider clock) => new AboutDocument(
    Client: new(http.Connection.RemoteIpAddress?.MapToIPv4().ToString()),
    Server: new(
        CurrentTime: clock.GetUtcNow().ToUnixTimeSeconds(),
        AboutVersion: 1,
        Conditions: ConditionInfo.Default,
        Services: registry.Services.Select(s => new ServiceDoc(
            s.Id, s.DisplayName, s.Auth,
            Actions:   registry.NodesOf(s.Id, NodeKind.Trigger).Select(NodeDoc.From).ToList(),
            Reactions: registry.NodesOf(s.Id, NodeKind.Reaction).Select(NodeDoc.From).ToList())).ToList())))
   .WithTags("Catalog").AllowAnonymous();

// NodeDoc.From: params = JsonSchemaExporter.GetJsonSchemaAsNode(jsonOptions, node.ParametersType, exporterOptions)
//               outputs = public properties of node.OutputType (name in snake_case, JSON type, [Description])
```

A CI test snapshots `about.json` (Verify-style approval test): any change to the catalogue is visible in the pull request diff, and a test checks that every node has a description, a params schema and at least one output.

---

## 9. Adding a new service, step by step

Example: a tiny **ntfy** service (push notifications to a phone, no account needed) with one reaction. This is also the kind of trivial node we can add live during the defense (ENG-EXT criterion).

**1. Create the project** (references `Area.Abstractions` only):

```bash
cd server/src
dotnet new classlib -n Area.Connectors.Ntfy
dotnet add Area.Connectors.Ntfy reference Area.Abstractions
dotnet sln ../Area.sln add Area.Connectors.Ntfy
```

**2. Write the node** (`SendNotificationReaction.cs`):

```csharp
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Ntfy;

public sealed record SendNotificationParams(
    [property: Required, RegularExpression("^[A-Za-z0-9_-]{1,64}$"), Description("ntfy topic name")] string Topic,
    [property: Required, StringLength(4096), Description("Notification text, accepts {{ references }}")] string Message);

public sealed record SendNotificationOutput(
    [property: Description("Id of the notification")] string NotificationId);

public sealed class SendNotificationReaction(IHttpClientFactory http)
    : Reaction<SendNotificationParams, SendNotificationOutput>
{
    public override string Type => "ntfy.send_notification";
    public override string Description => "Sends a push notification to an ntfy topic.";

    protected override async Task<SendNotificationOutput> ExecuteAsync(
        SendNotificationParams p, ReactionContext ctx, CancellationToken ct)
    {
        var client = http.CreateClient("ntfy");                       // BaseAddress https://ntfy.sh/ (fixed host: no SSRF)
        using var response = await client.PostAsync(p.Topic, new StringContent(p.Message), ct);
        response.EnsureSuccessStatusCode();                           // 5xx -> Transient, 4xx -> Permanent (ErrorClassifier)
        var body = await response.Content.ReadFromJsonAsync<NtfyResponse>(ct);
        return new SendNotificationOutput(body!.Id);
    }

    private sealed record NtfyResponse(string Id);
}
```

**3. Register it** (`NtfyConnector.cs`), the only "wiring" file:

```csharp
public static class NtfyConnector
{
    public static IServiceCollection AddNtfyConnector(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("ntfy", "ntfy", AuthKind.None));
        services.AddNode<SendNotificationReaction>();
        services.AddHttpClient("ntfy", c => c.BaseAddress = new Uri("https://ntfy.sh/"));
        return services;
    }
}
```

**4. Add one line** in `Area.Api/Program.cs`: `builder.Services.AddNtfyConnector();`
(Adding a node to an *existing* service skips steps 1 and 4: one new file + one `AddNode<T>()` line.)

**5. Test** (`Area.Connectors.Tests`): call `ExecuteAsync` with a fake `HttpMessageHandler`; the registry test automatically checks the new node has a description, schema and outputs.

**6. Check:** `docker compose up --build`, then `curl localhost:8080/about.json | jq '.server.services[] | select(.name=="ntfy")'`. The web builder shows it with no client change.

What the engine, the validator, the database and the clients needed: **nothing**. The commit touches only the new project and its registration.

### The contracts behind it (`Area.Abstractions`, ~150 lines)

```csharp
public enum NodeKind { Trigger, Reaction }
public enum AuthKind { None, OAuth2, WebhookUrl }

public sealed record ServiceInfo(string Id, string DisplayName, AuthKind Auth,
    string[]? Scopes = null, OAuth2Endpoints? OAuth2 = null);

/// Common contract: description + validation. Engine-agnostic.
public interface INodeType
{
    string Type { get; }               // "<service>.<name>", stable, never renamed
    string ServiceId { get; }          // prefix of Type
    NodeKind Kind { get; }
    string Description { get; }
    Type ParametersType { get; }       // record -> JSON Schema in about.json
    Type OutputType { get; }           // record -> declared output keys
    IReadOnlyList<ValidationError> Validate(JsonElement parameters);   // save time
}

public interface ITriggerNode : INodeType
{
    TimeSpan DefaultPollInterval { get; }
    Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct);   // hook time
}

public interface IReactionNode : INodeType
{
    Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct); // run time
}

public sealed record TriggerContext(Guid AreaId, Guid UserId, JsonElement Parameters,
    JsonElement? Cursor, IConnectionAccessor Connection);
public sealed record PollResult(IReadOnlyList<TriggerEvent> Events, JsonElement? NextCursor);
public sealed record TriggerEvent(string Key, object Output);   // Key used for dedup
public sealed record ReactionContext(Guid UserId, string IdempotencyKey,
    JsonElement Parameters, IConnectionAccessor Connection);

public interface IConnectionAccessor           // implemented in Infrastructure
{
    Task<string> GetAccessTokenAsync(CancellationToken ct);    // decrypts, refreshes if expired
}

public class PermanentNodeException(string code, string message) : Exception(message) { public string Code => code; }
public class TransientNodeException(string message, TimeSpan? retryAfter = null) : Exception(message) { public TimeSpan? RetryAfter => retryAfter; }

// Typed base classes do the JSON <-> record conversion and the DataAnnotations checks:
public abstract class Reaction<TParams, TOutput> : IReactionNode { /* ... */ }
public abstract class Trigger<TParams, TOutput> : ITriggerNode { /* ... */ }
```

At startup, `NodeRegistry` fails fast if two nodes share a `Type`, a `Type` prefix does not match a registered service, or a params/output record cannot produce a schema. A broken connector stops the server at boot, not at 3 a.m.

---

## 10. API surface

All JSON, all described in OpenAPI (`/openapi/v1.json`, browsable UI at `/scalar`), errors as RFC 9457 problem details with a translatable `code`. A CI test compares the served OpenAPI document with the committed one.

| Area | Method and path | Purpose |
| --- | --- | --- |
| Infra | `GET /health` | Per-dependency status: database, OIDC provider, hook scheduler heartbeat (SYS-HEALTH) |
| | `GET /about.json` | Catalogue (section 8), public |
| | `GET /openapi/v1.json`, `GET /scalar` | Contract and browsable UI |
| Auth | `POST /api/auth/register` | Email + password, sends a confirmation link |
| | `POST /api/auth/confirm` | Confirm the account with the token from the email |
| | `POST /api/auth/login` | Returns access JWT (15 min) + refresh token |
| | `POST /api/auth/refresh`, `POST /api/auth/logout` | Rotate / revoke refresh token |
| | `GET /api/auth/oidc/{provider}/start`, `GET /api/auth/oidc/{provider}/callback` | OIDC login (PKCE, state, redirect allow list: SEC-AUTH) |
| | `GET /api/me` | Current user |
| Services | `GET /api/services` | Catalogue entries + this user's connection status per service |
| | `GET /api/services/{service}/connect` | Starts OAuth2 (returns/redirects to the provider URL) |
| | `GET /api/services/{service}/callback` | OAuth2 callback, stores encrypted tokens |
| | `PUT /api/services/discord/connection` | Saves a Discord webhook URL (host must be `discord.com`) |
| | `DELETE /api/services/{service}/connection` | Disconnect (revokes when the provider supports it) |
| Areas | `GET /api/areas` | List, with last run status (web + mobile) |
| | `POST /api/areas` | Create (validated) |
| | `POST /api/areas/validate` | Validate without saving (builder "check" button) |
| | `GET /api/areas/{id}`, `PUT /api/areas/{id}`, `DELETE /api/areas/{id}` | Read / replace / delete |
| | `PATCH /api/areas/{id}` `{ "enabled": false }` | Enable / disable (mobile) |
| Runs | `GET /api/areas/{id}/runs?limit=20` | Executions of one area |
| | `GET /api/runs/{id}` | One run with its steps (inputs, outputs, errors) |
| | `GET /api/runs?status=dead_letter` | Dead letter store (ENG-RETRY) |
| | `POST /api/runs/{id}/replay` | Replay a dead-lettered run |
| Hooks (final, optional) | `POST /hooks/github/{areaId}` | GitHub webhook, HMAC signature verified, feeds the same dedup pipeline |

---

## 11. MVP vs final, and the next defense demo

### Scope

| Topic | MVP (end of week 4, about 1/3) | Final |
| --- | --- | --- |
| Deployment | `docker compose up`: db, server, web (+ `.apk` if the Flutter build in Docker works, else built outside and documented) | Same + apk always from Compose, CI deploys |
| Auth | Register, confirm, login (local); OIDC started | OIDC done, SEC-AUTH (PKCE, rate limits, allow list) on web and mobile |
| Services | Timer, GitHub, Discord, Gmail (S = 4) | + Drive, Calendar (S = 6, 4 with OAuth2) |
| Actions / reactions | `timer.every_x_minutes`, `github.issue_opened`, `gmail.new_mail` / `discord.send_message`, `gmail.send_mail`, `github.create_issue` (A + R = 6) | A = 7, R = 5 (A + R = 12) |
| Connector model | Code-first registry, `about.json` generated (ENG-EXT shown) | + HOWTOCONTRIBUTE.md, live node addition at defense |
| Workflow | Trigger + condition + 2 branches, templating with save-time reference check | Workflow with 4+ reactions on one path, node-to-node data (`{{archive.file_url}}`) |
| Hooks | Polling + cursors + `seen_events` dedup | Optional GitHub webhook on the same pipeline |
| Engine | Run history with steps; simple bounded retry | Full ENG-RETRY: classification, unknown-outcome handling, dead letter, replay, config |
| Security / systems | Tokens encrypted (SEC-CRYPTO), `/health` (SYS-HEALTH), dependency scan in CI (SEC-DEPS) | Evidence notes, key rotation, health checks bounded at 1 s |
| Web client | Login, services, wizard builder, list + runs, FR/EN on the main flow | Accessibility audit (WCAG AA), polish |
| Mobile client | Login with configurable server, list, enable/disable, runs | SEC-AUTH on mobile, TalkBack audit |
| Docs | This file, 3 ADRs, OpenAPI | README, HOWTOCONTRIBUTE, post-mortem, audit report |

### Docker Compose for the demo

The subject no longer imposes container names or ports; we keep the classic convention, already implemented in [`explorations/docker-compose.yml`](../../explorations/docker-compose.yml), which is the starting point of the real stack:

| Service | Role | Reachable at |
| --- | --- | --- |
| `db` | PostgreSQL 17, healthcheck `pg_isready`, named volume | internal only |
| `server` | Area.Api (API + engine BackgroundServices), waits for `db` healthy | `http://localhost:8080` (`/health`, `/about.json`, `/openapi/v1.json`) |
| `client_web` | Svelte build served by nginx, API URL passed at build time (`VITE_API_URL`) | `http://localhost:8081`, apk at `http://localhost:8081/client.apk` |
| `client_mobile` | Flutter build that writes the `.apk` into the shared volume, then exits (profile `mobile` until the Docker build is proven) | `docker compose --profile mobile up --build` |

Changes needed for the MVP compared to the exploration: pass `AREA_TOKEN_KEY` and the OAuth2 client ids/secrets to `server` through `.env` (never committed), and drop `EnsureCreated()` for EF Core migrations applied at startup.

### What we show live (about 7 minutes)

1. `docker compose up --build` from a clean clone (or already running + `docker compose ps` showing db healthy).
2. `curl localhost:8080/health` -> database up, scheduler heartbeat recent. `localhost:8080/scalar` -> OpenAPI UI. `localhost:8080/about.json` -> catalogue.
3. Web client (`localhost:8081`): register, log in, **Services**: GitHub and Gmail connected (OAuth2), Discord webhook saved.
4. **Builder**: create "Bug triage" with the wizard (When / Only if / Then / Otherwise). Show a rejected save: reference `{{trigger.titel}}` -> error under the field.
5. On GitHub, open an issue **with** label `bug` -> within ~30 s: Discord alert + email in the lead's inbox. Open one **without** the label -> Discord "new issue" only.
6. **Runs** page: two runs, branch `then` / `else`, each step with its input and output. Same on the mobile app if available; disable the workflow from the phone, open a new issue, nothing happens.
7. Dedup: `docker compose restart server` -> no duplicate message for already-seen issues.
8. (If time) Show the code of one node and its one-line registration: "this is how a connector is added".

Fallback: a screen recording of steps 3-7 (the subject asks for it when relying on third parties).

---

## 12. Open questions

1. **Discord connection:** paste a webhook URL (simple, one channel per connection) or OAuth2 with the `webhook.incoming` scope (user picks the channel, counts as OAuth2)? And can a user have several Discord channels / GitHub accounts? Today: one connection per service per user (`unique(user_id, service_id)`).
2. **Empty branches:** this doc says valid. Does the builder allow it, or warn?
3. **Missing value policy:** empty string + warning, and permanent failure only if a required param ends up empty. OK for everyone, including the mobile display of warnings?
4. **Translations of the catalogue:** client-side keys from node type ids (proposed) or server-side `.resx` with `Accept-Language`?
5. **App sessions:** bearer JWT + refresh token for both clients (proposed), or HttpOnly cookie for the web client (safer against XSS, needs CSRF protection)?
6. **First poll baseline:** when a workflow is enabled, existing items are marked seen without firing. And when it is re-enabled after a week off: fire for what happened meanwhile, or baseline again? (Proposed: baseline again.)
7. **Run history retention:** how long do we keep runs and `seen_events` (proposed: 30 days for runs, `seen_events` as long as the area exists)?
8. **Editing an enabled workflow:** keep `trigger_state` if the trigger params are unchanged, reset (baseline) if the trigger changed. Agreed?
9. **Webhooks:** do we spend time on GitHub webhooks for the final (needs a tunnel for the demo), or stay 100% polling?
10. **Gmail in Google "testing" mode:** test users must be added by hand, and refresh tokens expire after 7 days in testing mode. Who owns the Google Cloud project and the test user list before the demo?
11. **ADR location:** the bootstrap suggests `docs/adr/`; we keep them in `docs/architecture/decision-records/` next to the architecture they justify. Confirm before ENG-ADR is evaluated.

# Database model (proposal)

**Status: research proposal.** This is the model we plan to use in PostgreSQL. It will be validated and turned into EF Core migrations in task S2. The SQL version is in [../../explorations/db/schema.sql](../../explorations/db/schema.sql) and runs on PostgreSQL 17 as is.

Why PostgreSQL: see [tech/persistence.md](../tech/persistence.md). How the engine uses these tables: see [area.md section 7](area.md#7-hooks-and-engine-execution-model).

## The model at a glance

Four groups of tables:

| Group | Tables | Question it answers |
| --- | --- | --- |
| **Accounts** | `users`, `user_identities`, `email_confirmations`, `refresh_tokens` | Who is the user, and how do they log in? |
| **Connected services** | `user_services`, `oauth_states` | Which GitHub / Gmail / Discord accounts did they connect? |
| **AREAs** | `areas` | Which automations did they create? |
| **Execution** | `seen_events`, `runs`, `run_steps` | What happened, and did it work? |

```mermaid
erDiagram
    users ||--o{ user_identities : "logs in with Google"
    users ||--o{ email_confirmations : "confirms email"
    users ||--o{ refresh_tokens : "has sessions"
    users ||--o{ oauth_states : "is connecting"
    users ||--o{ user_services : "connects"
    users ||--o{ areas : "creates"
    areas ||--o{ seen_events : "has already seen"
    areas ||--o{ runs : "is executed as"
    runs ||--o{ run_steps : "is made of"

    users {
        uuid id PK
        text email UK
        text password_hash "null if Google only"
        timestamptz email_confirmed_at
        text locale "en or fr"
    }
    user_identities {
        uuid id PK
        uuid user_id FK
        text provider "google"
        text subject "Google user id"
    }
    email_confirmations {
        text token_hash PK
        uuid user_id FK
        timestamptz expires_at
    }
    refresh_tokens {
        uuid id PK
        uuid user_id FK
        text token_hash UK
        timestamptz expires_at
    }
    oauth_states {
        text state PK
        uuid user_id FK
        text service_id
        text code_verifier "PKCE"
    }
    user_services {
        uuid id PK
        uuid user_id FK
        text service_id "github, gmail, discord"
        text external_account "login or email"
        bytea access_token_enc "encrypted"
        bytea refresh_token_enc "encrypted"
        text status "active, needs_reconnect"
    }
    areas {
        uuid id PK
        uuid user_id FK
        text name
        bool enabled
        jsonb definition "the workflow"
        text trigger_type "copied from definition"
        timestamptz next_poll_at "when to check again"
        jsonb trigger_state "where the last check stopped"
    }
    seen_events {
        uuid area_id PK
        text event_key PK "github:issue:repo#42"
    }
    runs {
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb trigger_output "event data"
        text status "queued to succeeded or dead_letter"
        text branch "then or else"
    }
    run_steps {
        uuid id PK
        uuid run_id FK
        text node_id "alert_discord"
        text status
        int attempts
        jsonb output
    }
```

## Each table in plain words

| Table | One row = | Example |
| --- | --- | --- |
| `users` | one person with an AREA account | `arthur@example.com`, locale `fr` |
| `user_identities` | a Google account the user logs in with | provider `google`, subject `10945…` |
| `email_confirmations` | a pending "confirm your email" link | expires in 24 h |
| `refresh_tokens` | a logged-in session on the web or the phone | revoked on logout |
| `oauth_states` | a "Connect GitHub" click waiting for GitHub's answer | deleted after the callback or after 10 min |
| `user_services` | a connected third-party account, tokens encrypted | Arthur's GitHub account `arthur-p` |
| `areas` | one automation | "Bug triage": new issue → Discord (+ Gmail if bug) |
| `seen_events` | an event an AREA has already handled | issue `#42` of `area-team/area` |
| `runs` | one execution of an AREA for one event | issue #42 → branch `then` → `succeeded` |
| `run_steps` | one reaction inside a run | `alert_discord` succeeded after 1 attempt |

## Following one AREA through the tables

The MVP example: *new GitHub issue → if label "bug" → Discord message + Gmail mail, otherwise Discord only.*

1. **Arthur signs up.** One row in `users`, one in `email_confirmations`. He clicks the link: `email_confirmed_at` is set.
2. **He connects GitHub.** One row in `oauth_states` (random `state` + PKCE secret). GitHub calls us back, we check the `state`, then save one row in `user_services` with the token **encrypted**. Same for Gmail and Discord.
3. **He creates the AREA in the web builder.** One row in `areas`. The whole workflow is in the `definition` column, as JSON ([full example](../../explorations/area-format/mvp-bug-triage.json)):

   ```json
   {
     "trigger":   { "type": "github.issue_opened", "params": { "repository": "area-team/area" } },
     "condition": { "params": { "left": "{{trigger.labels}}", "operator": "contains", "right": "bug" } },
     "then": [ { "type": "discord.send_message" }, { "type": "gmail.send_mail" } ],
     "else": [ { "type": "discord.send_message" } ]
   }
   ```

   `trigger_type` (`github.issue_opened`) and `next_poll_at` are copied into real columns so the scheduler can find due AREAs with an index, without reading the JSON.
4. **Every few seconds, the engine asks:** `SELECT … FROM areas WHERE enabled AND next_poll_at <= now()`. Our AREA is due: the engine asks GitHub for new issues since `trigger_state` (the last issue number seen).
5. **Issue #42 is new.** In **one transaction**: insert `seen_events (area, 'github:issue:area-team/area#42')` and a row in `runs` with the issue data in `trigger_output`. If another worker already inserted that event, the primary key refuses the insert and nothing runs twice.
6. **The run executes.** The condition is true (label `bug`), so `branch = 'then'`. One row in `run_steps` per reaction: `alert_discord` and `mail_lead`, each with its `attempts`, `input` and `output`.
7. **Gmail fails once** (timeout): the run goes to `waiting_retry`, the step is retried. It works: the run becomes `succeeded`. After 4 failures it would be `dead_letter` and could be replayed by hand.
8. **The web and mobile clients** read `runs` and `run_steps` to show the history: "issue #42 · then · 2/2 reactions OK".

## Why this shape

| Choice | Why | Rejected alternative |
| --- | --- | --- |
| Workflow in one `jsonb` column | A workflow is always loaded and saved as a whole, and each reaction has different parameters | One table per node and per parameter: many joins and rewrites on every save ([decision 02](decision-records/02-workflow-storage.md)) |
| Some JSON fields copied into columns (`trigger_type`, `next_poll_at`) | The scheduler searches them all the time: they need an index | Searching inside the JSON on every poll |
| `seen_events` primary key | The database itself guarantees an event fires once, even with two workers | Checking in C# before inserting: two workers can both pass the check |
| `seen_events` separate from `runs` | When an AREA is enabled, existing issues are marked "seen" without running; old runs can be deleted without forgetting what was seen | One table: enabling an AREA on a repo with 30 issues would fire 30 times |
| `definition_snapshot` in `runs` | Editing an AREA must not change a run waiting for a retry | Reading the current definition: a retry could run a different workflow |
| Tokens encrypted (`bytea`) | Tokens are our most sensitive data (SEC-CRYPTO); the key is outside the database | Plain text: a database dump gives access to every user's GitHub and Gmail |
| `uuid` ids | Ids appear in URLs and in the API: not guessable, generated anywhere | `serial` ints: `/areas/1`, `/areas/2` invite guessing |

## Open questions (to settle in S2)

1. How long do we keep `runs` and `seen_events`? (Proposal: runs 30 days, seen events as long as the AREA exists.)
2. Discord: webhook URL stored in `user_services` (proposal) or OAuth2?
3. Can a user connect two accounts of the same service (two GitHub accounts)? The `UNIQUE (user_id, service_id, external_account)` already allows it.
4. Do we need an `audit_log` table for security evidence (logins, token use)?

# Database schema

PostgreSQL schema of the AREA server, read from a database migrated with every EF Core migration in `src/server/src/Area.Infrastructure/Migrations` (`InitialCreate`, `RunStatusFailed`). Every foreign key uses `ON DELETE CASCADE`: deleting a user deletes their areas, runs and connections.

```mermaid
erDiagram
    users ||--o{ areas : "owns"
    users ||--o{ user_services : "connects"
    users |o--o{ oauth_states : "starts"
    users ||--o{ user_identities : "logs in with"
    users ||--o{ refresh_tokens : "holds"
    users ||--o{ email_confirmations : "confirms"
    areas ||--o{ runs : "triggers"
    areas ||--o{ seen_events : "remembers"
    runs ||--o{ run_steps : "contains"

    users {
        uuid id PK
        text email UK
        text password_hash "PBKDF2 hash, null for OIDC only"
        timestamptz email_confirmed_at "nullable"
        text locale "en or fr"
        timestamptz created_at
    }

    areas {
        uuid id PK
        uuid user_id FK
        text name
        bool enabled "default true"
        jsonb definition "trigger, condition, reactions"
        int definition_version
        text trigger_type "e.g. github.new_issue"
        int poll_interval_seconds "at least 60"
        timestamptz next_poll_at "scheduler due date"
        jsonb trigger_state "trigger cursor"
        timestamptz created_at
        timestamptz updated_at
    }

    seen_events {
        uuid area_id PK, FK
        text event_key PK "dedup of trigger events"
        timestamptz seen_at
    }

    runs {
        uuid id PK
        uuid area_id FK
        text event_key
        jsonb definition_snapshot "area as it was at run time"
        jsonb trigger_output
        text status "queued running waiting_retry succeeded failed dead_letter"
        text branch "then or else, nullable"
        timestamptz next_attempt_at "nullable"
        text error_code "nullable"
        timestamptz created_at
        timestamptz finished_at "nullable"
    }

    run_steps {
        uuid id PK
        uuid run_id FK "unique with node_id"
        text node_id
        text node_type
        text status "running succeeded failed unknown"
        int attempts
        text idempotency_key UK
        jsonb input "nullable"
        jsonb output "nullable"
        text error_code "nullable"
        text error_message "nullable"
        timestamptz started_at
        timestamptz finished_at "nullable"
    }

    user_services {
        uuid id PK
        uuid user_id FK "unique with service_id and account"
        text service_id "e.g. gmail"
        text external_account
        bytea access_token_enc "AES-256-GCM"
        bytea refresh_token_enc "AES-256-GCM, nullable"
        timestamptz expires_at "nullable"
        text scopes "nullable"
        text status "active or needs_reconnect"
        int key_version
        timestamptz created_at
    }

    oauth_states {
        text state PK
        uuid user_id FK "nullable"
        text service_id
        text code_verifier "PKCE"
        text redirect_uri
        timestamptz expires_at
    }

    user_identities {
        uuid id PK "NOT USED YET (OIDC login)"
        uuid user_id FK
        text provider UK "unique with subject"
        text subject
    }

    refresh_tokens {
        uuid id PK "NOT USED YET"
        uuid user_id FK
        text token_hash UK
        timestamptz expires_at
        timestamptz revoked_at "nullable"
        timestamptz created_at
    }

    email_confirmations {
        text token_hash PK "NOT USED YET"
        uuid user_id FK
        timestamptz expires_at
        timestamptz used_at "nullable"
    }
```

## Tables

| Table | Holds | Used by |
| --- | --- | --- |
| `users` | Accounts. The password is stored as a salted PBKDF2 hash, never in clear. | Register, login, `/me` |
| `areas` | One automation: its JSON definition (trigger, condition, reactions), its polling schedule and the trigger cursor. | Areas API, scheduler |
| `seen_events` | Every trigger event an area already handled, so the same issue never runs twice. | Run queue |
| `runs` | One execution of an area for one event, with a copy of the definition at that time and its status. | Run worker, run history |
| `run_steps` | One row per node executed in a run (input, output, error, attempts). The idempotency key stops a reaction from being sent twice. | Run worker, run history |
| `user_services` | OAuth2 connections to an external service; tokens encrypted with AES-256-GCM. | OAuth2 flow, Gmail nodes |
| `oauth_states` | Short-lived state and PKCE verifier of an OAuth2 connection in progress. | OAuth2 flow |
| `user_identities` | Login through an external provider (OpenID Connect). | Not used yet |
| `refresh_tokens` | Refresh tokens for the login session. | Not used yet: a login token lasts 24 h |
| `email_confirmations` | Email confirmation links. | Not used yet |

## Constraints worth knowing

- `users.email` is unique.
- `areas.poll_interval_seconds` is at least 60.
- `runs.status` is one of `queued`, `running`, `waiting_retry`, `succeeded`, `failed`, `dead_letter`; `runs.branch` is `then` or `else`.
- `run_steps.status` is one of `running`, `succeeded`, `failed`, `unknown`; a node runs at most once per run (`run_id`, `node_id` unique).
- `user_services` is unique per (`user_id`, `service_id`, `external_account`); `status` is `active` or `needs_reconnect`.
- Indexes: `areas_due_idx` (areas due for a poll, enabled only), `runs_history_idx` (history of an area, newest first), `runs_todo_idx` (runs waiting for the worker).

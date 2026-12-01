-- AREA database schema: PROPOSAL (research), not the final migration.
-- Explained in docs/architecture/database.md. Tested on PostgreSQL 17.
-- The real schema will be written as EF Core migrations (task S2).

-- ---------- Accounts ----------

CREATE TABLE users (
    id                 uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    email              text        NOT NULL UNIQUE,
    password_hash      text,                                   -- NULL if the user only logs in with Google (OIDC)
    email_confirmed_at timestamptz,                            -- NULL until the confirmation link is clicked
    locale             text        NOT NULL DEFAULT 'en' CHECK (locale IN ('en', 'fr')),
    created_at         timestamptz NOT NULL DEFAULT now()
);

-- "Log in with Google": one row per external identity linked to a user.
CREATE TABLE user_identities (
    id       uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id  uuid NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    provider text NOT NULL,                                    -- 'google'
    subject  text NOT NULL,                                    -- the provider's user id ("sub")
    UNIQUE (provider, subject)
);

CREATE TABLE email_confirmations (
    token_hash text        PRIMARY KEY,                        -- we store a hash, never the token itself
    user_id    uuid        NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    expires_at timestamptz NOT NULL,
    used_at    timestamptz
);

-- App sessions (web and mobile): long-lived refresh tokens, hashed.
CREATE TABLE refresh_tokens (
    id         uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id    uuid        NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    token_hash text        NOT NULL UNIQUE,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now()
);

-- ---------- Connected services ----------

-- Pending OAuth2 connection: lives a few minutes, between "Connect GitHub" and the callback.
CREATE TABLE oauth_states (
    state         text        PRIMARY KEY,                     -- random value sent to the provider
    user_id       uuid        REFERENCES users (id) ON DELETE CASCADE,
    service_id    text        NOT NULL,                        -- 'github', 'gmail', ...
    code_verifier text        NOT NULL,                        -- PKCE secret
    redirect_uri  text        NOT NULL,
    expires_at    timestamptz NOT NULL
);

-- A user's account on a third-party service, with its tokens ENCRYPTED (SEC-CRYPTO).
CREATE TABLE user_services (
    id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id           uuid        NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    service_id        text        NOT NULL,                    -- 'github', 'gmail', 'discord'
    external_account  text        NOT NULL,                    -- shown in the UI: GitHub login, Gmail address
    access_token_enc  bytea       NOT NULL,                    -- AES-GCM, key outside the database
    refresh_token_enc bytea,
    expires_at        timestamptz,
    scopes            text,
    status            text        NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'needs_reconnect')),
    key_version       int         NOT NULL DEFAULT 1,          -- which encryption key was used (rotation)
    created_at        timestamptz NOT NULL DEFAULT now(),
    UNIQUE (user_id, service_id, external_account)
);

-- ---------- AREAs (workflows) ----------

CREATE TABLE areas (
    id                    uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id               uuid        NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    name                  text        NOT NULL,
    enabled               boolean     NOT NULL DEFAULT true,
    definition            jsonb       NOT NULL,                -- the workflow: trigger, condition, reactions
    definition_version    int         NOT NULL DEFAULT 1,      -- +1 on every edit
    -- Copied out of `definition` so the scheduler can search them fast:
    trigger_type          text        NOT NULL,                -- 'github.issue_opened'
    poll_interval_seconds int         NOT NULL DEFAULT 300 CHECK (poll_interval_seconds >= 60),
    next_poll_at          timestamptz NOT NULL DEFAULT now(),
    trigger_state         jsonb       NOT NULL DEFAULT '{}',   -- where the last poll stopped (last issue number, etag)
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now()
);
-- "Which enabled AREAs must be polled now?" (asked every few seconds)
CREATE INDEX areas_due_idx ON areas (next_poll_at) WHERE enabled;
CREATE INDEX areas_user_idx ON areas (user_id);

-- ---------- Execution ----------

-- Events already seen by an AREA. The primary key is what prevents an event from firing twice.
CREATE TABLE seen_events (
    area_id   uuid        NOT NULL REFERENCES areas (id) ON DELETE CASCADE,
    event_key text        NOT NULL,                            -- e.g. 'github:issue:area-team/area#42'
    seen_at   timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (area_id, event_key)
);

-- One execution of an AREA for one event.
CREATE TABLE runs (
    id                  uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    area_id             uuid        NOT NULL REFERENCES areas (id) ON DELETE CASCADE,
    event_key           text        NOT NULL,
    definition_snapshot jsonb       NOT NULL,                  -- the workflow as it was when the event arrived
    trigger_output      jsonb       NOT NULL,                  -- event data: title, author, labels, url...
    status              text        NOT NULL DEFAULT 'queued'
                        CHECK (status IN ('queued', 'running', 'waiting_retry', 'succeeded', 'dead_letter')),
    branch              text        CHECK (branch IN ('then', 'else')),  -- which side of the condition ran
    next_attempt_at     timestamptz,
    error_code          text,
    created_at          timestamptz NOT NULL DEFAULT now(),
    finished_at         timestamptz
);
CREATE INDEX runs_todo_idx ON runs (status, next_attempt_at);
CREATE INDEX runs_history_idx ON runs (area_id, created_at DESC);

-- One step (condition or reaction) inside a run.
CREATE TABLE run_steps (
    id              uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    run_id          uuid        NOT NULL REFERENCES runs (id) ON DELETE CASCADE,
    node_id         text        NOT NULL,                      -- id inside the definition: 'alert_discord'
    node_type       text        NOT NULL,                      -- 'discord.send_message'
    status          text        NOT NULL DEFAULT 'running'
                    CHECK (status IN ('running', 'succeeded', 'failed', 'unknown')),
    attempts        int         NOT NULL DEFAULT 0,
    idempotency_key text        NOT NULL UNIQUE,               -- '<run id>:<node id>', sent to the reaction
    input           jsonb,                                     -- params after {{...}} replacement
    output          jsonb,                                     -- values published for the next steps
    error_code      text,
    error_message   text,
    started_at      timestamptz NOT NULL DEFAULT now(),
    finished_at     timestamptz,
    UNIQUE (run_id, node_id)
);

# AREA server

ASP.NET Core (.NET 10) application server. Architecture: [the architecture page of the documentation site](../../documentation/AREA/src/routes/developer/architecture/+page.svelte).

## Run

```bash
cd src/server
dotnet run --project src/Area.Api      # http://localhost:8080
```

The server starts with or without a database. With one, it applies the migrations found in
`src/Area.Infrastructure/Migrations` before serving the first request. Without one, the data
layer stays off and OpenAPI, `/about.json` and the tests keep working - nothing is guessed.

```bash
ConnectionStrings__Database="Host=localhost;Port=5432;Database=area;Username=area;Password=$POSTGRES_PASSWORD" \
  dotnet run --project src/Area.Api
```

`POSTGRES_PASSWORD` is the same variable the root `docker-compose.yml` (and
`explorations/docker-compose.yml`) feeds to the database, so one secret serves both. Never commit a password: read it from your own `.env`, which stays local.

With Docker, from the repo root, the same server runs next to PostgreSQL 19 and the web client:

```bash
cp .env.example .env && docker compose up --build    # http://localhost:8080
```

| URL | What |
| --- | --- |
| `GET /openapi.json` | OpenAPI document of the API |
| `GET /about.json` | Services, actions and reactions, generated from the node registry |

### Connector credentials

A node uses the account the user connected on the Services page (`/connections/{service}/start`)
first. Without one, it falls back to a token read from the environment (or `.env` with Docker).
`GET /connections` tells the logged-in user, for each OAuth2 service, whether it is connected and which credential
its nodes use: `user_grant`, `deployment_token` or `none`.

| Variable | Used by | What |
| --- | --- | --- |
| `GITHUB_TOKEN` | `github.*` | Deployment token for users who have not connected GitHub. A user's grant (`GITHUB_OAUTH_*` in `.env`, provider `Area__OAuth__github__*`) always wins; a grant that must be reconnected stops the step instead of switching to this token. Empty: those calls are anonymous, 60 per hour for the whole stack. |
| `GMAIL_ACCESS_TOKEN` | `gmail.*` | OAuth access token with the `gmail.send` and `gmail.readonly` scopes. Optional fallback for users who have not connected Gmail: without either, the Gmail nodes fail with `no_credentials`. |
| `GMAIL_ACCOUNT` | `gmail.*` | Mailbox to use, `me` (the token's own account) when empty. Not passed by `docker-compose.yml`, so the container always uses `me`. |
| `NOTION_OAUTH_*` | `notion.*` | Client id, secret and redirect URI of the Notion integration (provider `Area__OAuth__notion__*`). There is no environment token: without a connection the Notion nodes fail with `not_connected`. Notion issues no refresh token, so a connection that stops working must be made again on the Services page. |
| `SLACK_OAUTH_*` | `slack.*` | Client id, secret and redirect URI of the Slack app (provider `Area__OAuth__slack__*`). The bot scopes asked are `channels:read`, `channels:history` and `chat:write`; a private channel also needs `groups:read` and `groups:history`, and the app must be invited to each channel. There is no environment token: without a connection the Slack nodes fail with `not_connected`, and a connection Slack revokes must be made again on the Services page. |
| `GITLAB_BASE_URL` | `gitlab.*` | Root of the GitLab instance, `https://gitlab.com` when empty, without a trailing slash. The API calls go to `<root>/api/v4`, and `docker-compose.yml` builds the OAuth endpoints (`/oauth/authorize`, `/oauth/token`, `/api/v4/user`) from the same value, so a token is only ever sent to that host. |
| `GITLAB_OAUTH_*` | `gitlab.*` | Client id, secret, redirect URI and scopes of the GitLab application (provider `Area__OAuth__gitlab__*`). Reading issues needs the `read_api` scope, posting a note needs `api`, and the account label needs `read_user`; `GITLAB_OAUTH_SCOPES` defaults to `api read_user`. A `403` from GitLab tells the user to connect again with the scope granted. There is no environment token: without a connection the GitLab nodes fail with `not_connected`, and a token GitLab rejects with `401` must be replaced by connecting again on the Services page. |

## Sign in with an identity provider (OpenID Connect)

Besides email and password, a user can sign in with an identity provider. The login page lists the providers
from `GET /auth/oidc/providers`; with `docker compose up` that is `google`, once `GOOGLE_OAUTH_CLIENT_ID` is set
in `.env`. With no provider configured, the login page shows the password form only.

1. `GET /auth/oidc/{provider}/start` returns the provider URL (authorization code + PKCE, scope `openid email profile`).
2. The provider sends the browser to `GET /auth/oidc/callback`. The server reads the identity from the userinfo
   endpoint (`sub`, `email`, `email_verified`) and signs in the user linked to that identity in `user_identities`.
   A first sign-in creates a passwordless account, or joins the password account that has the same email when the
   provider says the email is verified. An unverified email never joins an existing account (`account_exists`).
3. The callback redirects to the web client (`Area__Web__LoginCallbackUrl`, default
   `http://localhost:8081/login/callback`) with a one-time code in the URL fragment, never the JWT.
4. The web client trades that code, with the state it started from, at `POST /auth/oidc/token` for the usual
   access token. A code works once and lives one minute.

Providers are configured under `Area__Login__{provider}__*`, with the same keys as `Area__OAuth__*`. A provider
with an empty `ClientId` stays off. To sign in with Google, the Google client must also list
`http://localhost:8080/auth/oidc/callback` among its authorized redirect URIs.

## Test and format

```bash
dotnet test
dotnet format
```

The `Integration` tests (the database ones) need Docker:
`dotnet test --filter Category!=Integration` runs everything else.

`src/server/openapi/area.json` is generated, never edited by hand: it is the API contract the clients build against, and `OpenApiContractTests` fails (and so does CI) when the app serves something else. After changing a route, refresh it from the repo root with `AREA_UPDATE_OPENAPI=1 dotnet test src/server/tests/Area.Api.Tests --filter FullyQualifiedName~OpenApiContractTests` and commit the file with the change.

No test needs a database. If you exported `ConnectionStrings__Database` to run the server in another
terminal, `dotnet test` inherits it and the API tries to migrate that database at startup: run the
tests with `Database__MigrateAtStartup=false`, or unset the variable first.

## Migrations

`dotnet tool restore` installs `dotnet ef` (the version is pinned in `dotnet-tools.json`). From the repo root:

```bash
dotnet ef migrations add <Name> --project src/server/src/Area.Infrastructure --startup-project src/server/src/Area.Infrastructure --output-dir Migrations
dotnet ef database update      --project src/server/src/Area.Infrastructure --startup-project src/server/src/Area.Infrastructure
```

The server applies migrations before serving its first request. To run it against a database someone
else migrates - a managed instance, or a stub in a test that only describes a dependency - set
`Database:MigrateAtStartup=false` in appsettings or `Database__MigrateAtStartup=false` in the
environment. The process then starts against that connection string without touching the schema.

The schema is the one the team validated ([database model page](../../documentation/AREA/src/routes/developer/database/+page.svelte), SQL in `explorations/db/schema.sql`). One owner per migration round, migrations reviewed like code: `Area.Api.Tests/DatabaseTests` applies them to a real PostgreSQL and checks the promises the engine is built on - one event starts one run, deleting a user leaves nothing behind, the scheduler finds the AREAs that are due.

Two things bite when you write against this layer, both because ids and defaults come from the
database rather than from your code:

- `Id`, `CreatedAt` and friends are store-generated, so they are still empty before `SaveChanges`.
  A child row added in the same batch as its parent (`RunStep` with its `Run`) inserts an empty
  foreign key and is rejected - save the parent first, then add the children.
- EF's change tracker rejects a second instance carrying a key it already knows, so a test that
  wants PostgreSQL itself to refuse a duplicate composite key (`seen_events`) must call
  `ChangeTracker.Clear()` first, otherwise it proves only that EF is watching.

## Where an automation stands

`GET /areas` and `GET /areas/{id}` (and the answer of `PATCH /areas/{id}`) carry `lastRunStatus` and `lastRunAt`: the status and the creation date of the automation's most recent run, whatever that status is (`queued` included), or `null` for both when it has no run yet - a scheduled poll that found nothing leaves none, see below. A client needs no call to `GET /areas/{id}/runs` per automation to draw the list.

## Run history

`GET /areas/{id}/runs` lists what the engine did, newest first. Three rules keep that list honest:

- **A run holds one event.** A poll can return several events the area never saw; the run acts on the
  first, in the order the trigger returned them, and leaves the others out of `seen_events`. The trigger's
  new cursor is not stored while such events remain, so the trigger reports them again and a later
  tick's run acts on the next one. Once nothing is left over the cursor is stored as usual (a null cursor
  keeps the old one).
- **A scheduled poll that found nothing leaves no run.** When no event is left to act on (none polled, or
  all already seen) the run row is deleted in the transaction that records the poll, steps included.
  A manual run (`event_key` starting with `manual:`) is always kept, and so is any run whose poll failed.
- **The status says what the steps say.** `runs.status` is one of:

  | Status | Meaning |
  | --- | --- |
  | `queued` | waiting for a worker |
  | `running` | taken by a worker |
  | `waiting_retry` | the poll failed transiently; `next_attempt_at` says when it is tried again |
  | `succeeded` | the poll worked and every step that ran succeeded |
  | `failed` | the poll worked but a reaction step failed; `error_code` is that of the earliest failed step |
  | `dead_letter` | the poll failed for good (permanent error, or attempts exhausted) |

  The worker commits `succeeded` when it records the poll, runs the reactions (each step saved as it
  finishes), then `FinishRunAsync` moves the run to `failed` if a step did. Between the two, a run whose
  reaction is about to fail reads `succeeded`.

The trigger step's `output` lists every event the poll returned, in order:
`{"events":[{"key": "...", "new": true, "acted": true, "output": {...}}]}`. `new` means the area had never
seen the event, so an event left for a later tick still reads `new: true`; `acted` says whether this
run is the one that acted on it, which is what the other events of the list were not.

## Validation errors

Every 400 of the API has one shape. `errors` maps a field path to its messages, exactly as before; the
messages are in **French**, the language of the product. `codes` sits next to it, with the same keys
and one code per message in the same order:

```json
{
  "title": "Requête invalide",
  "status": 400,
  "errors": { "definition.trigger.params.owner": ["Le champ owner est obligatoire."] },
  "codes":  { "definition.trigger.params.owner": ["missing_field"] }
}
```

The paths and the codes are the machine part of the answer: they are never translated and a code is
never renamed. A client that needs another language translates from the code, not from the message.
The codes live in `ValidationCodes` (`src/Area.Abstractions/Validation.cs`):

| Code | Meaning |
| --- | --- |
| `unknown_node_type` | the node type is not in the registry |
| `missing_field` | a field that must be present is absent or null |
| `empty_value` | the field is present but blank, or a list that needs an item is empty |
| `out_of_range` | a number, or the length of a text, is outside the allowed range |
| `bad_format` | the value does not have the expected shape (pattern, object, list, email address) |
| `not_allowed` | the value is well formed but not accepted here (operator, trigger id, node kind) |
| `invalid_reference` | the value must be a `{{ reference }}` and is not one, or a `{{ reference }}` is badly written |
| `unknown_reference` | a `{{ reference }}` reads a node that does not run before this one on its path, or a key that node does not declare in `about.json` |
| `duplicate_node_id` | two nodes of the workflow share one id |
| `unsupported_schema_version` | `schemaVersion` is not one this server reads (only `1`) |
| `invalid_json` | the JSON cannot be read, or a value has the wrong JSON type |
| `invalid_params` | a node's `params` is not an object; also the `error_code` of a run step whose params fail at run time |
| `name_length` | the automation name is empty or longer than 100 characters |
| `invalid_limit` | `limit` on `GET /areas/{id}/runs` is not a whole number |
| `password_length` | the password of `POST /auth/register` is shorter than 8 or longer than 128 characters |

A connector gives every validation attribute an explicit French `ErrorMessage` (the shared sentences are
in `ValidationMessages`); `NodeBase` picks the code from the attribute that failed. `Area.Api.Tests`
fails if an attribute of a registered node has no `ErrorMessage` or if a message contains English.

## Layout

| Project | Role |
| --- | --- |
| `src/Area.Abstractions` | Connector contracts: `INodeType`, `ITriggerNode`, `IReactionNode`, `Trigger<,>`, `Reaction<,>`, `AddService` / `AddNode<T>()` |
| `src/Area.Core` | `NodeRegistry` (startup checks), `AboutCatalog` (about.json and JSON Schemas) |
| `src/Area.Infrastructure` | EF Core `AreaDb`, the entities, the migrations, the startup migration step |
| `src/Area.Engine` | The run worker, the scheduler and the reaction pipeline: `HookScheduler`, `RunWorker`, `RunQueue`, `RetryPolicy` |
| `src/Area.Connectors.Timer` | Example connector: `timer.every_x_minutes`, `timer.every_day_at` |
| `src/Area.Connectors.GitHub` | GitHub connector (OAuth2): `github.new_issue`, `github.new_pull_request` (triggers), `github.comment_issue` (reaction) |
| `src/Area.Connectors.Discord` | Discord connector (webhook URL): `discord.send_webhook_message`, `discord.send_embed_message` |
| `src/Area.Connectors.Ntfy` | Push notifications through ntfy: `ntfy.send_notification`, `ntfy.send_priority_notification` (server set by `NTFY_SERVER`) |
| `src/Area.Connectors.Gmail` | Gmail connector: `gmail.new_message` (trigger), `gmail.send_email` (reaction) |
| `src/Area.Connectors.Notion` | Notion connector (OAuth2): `notion.new_page` (trigger), `notion.create_page` (reaction) |
| `src/Area.Connectors.Slack` | Slack connector (OAuth2): `slack.new_message` (trigger), `slack.post_message` (reaction) |
| `src/Area.Connectors.GitLab` | GitLab connector (OAuth2): `gitlab.new_issue` (trigger), `gitlab.comment_on_issue` (reaction) |
| `src/Area.Api` | Composition root (`Program.cs`), endpoints, OpenAPI |
| `tests/*` | xUnit tests, one project per layer |

Connectors reference only `Area.Abstractions`: they cannot touch the engine, the database or another connector.

## Add a connector

Full walkthrough: [the architecture page of the documentation site](../../documentation/AREA/src/routes/developer/architecture/+page.svelte). In short:

1. `dotnet new classlib -n Area.Connectors.Xxx` in `src/`, reference `Area.Abstractions`, add it to `Area.sln`.
2. One class per action (`Trigger<TParams, TOutput>`) or reaction (`Reaction<TParams, TOutput>`). Parameters and outputs are records; DataAnnotations (`[Required]`, `[Range]`, `[RegularExpression]`, `[StringLength]`, `[Description]`) become the JSON Schema in `about.json`. Each validation attribute takes a French `ErrorMessage` (see [Validation errors](#validation-errors)). See `Area.Connectors.Timer` for an example.
3. An `AddXxxConnector()` extension that calls `AddService(...)` and `AddNode<T>()` for each node.
4. One line in `src/Area.Api/Program.cs`: `builder.Services.AddXxxConnector();`

The registry checks at startup that ids are unique, well formed (`service.name`) and belong to a registered service: a broken connector stops the server at boot. `Area.Api.Tests` checks that every node has a description, a params schema and outputs.

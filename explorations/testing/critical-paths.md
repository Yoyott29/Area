# Critical paths and their tests (server)

Levels:

- **API**: the test drives the HTTP API.
- **Unit**: no HTTP. This includes component tests that use a real PostgreSQL.
- **API (added)**: nothing covered the path before; an API test was added.

A path with both levels is listed once, as API. Paths are relative to `src/server/tests/`;
`Api/` stands for `Area.Api.Tests/`, `Engine/` for `Area.Engine.Tests/`.

## Sign-in, registration, e-mail confirmation

| # | Path | Level | Test file |
|---|------|-------|-----------|
| 1 | Register, log in, read /me | API | Api/AuthTests.cs |
| 2 | Bad e-mail or password refused, duplicate e-mail 409 | API | Api/AuthTests.cs |
| 3 | Wrong password or unknown e-mail 401, missing or bad token 401 | API | Api/AuthTests.cs |
| 4 | Sign-up and sign-in rate limit | API | Api/AuthRateLimitTests.cs |
| 5 | Unconfirmed account 403 until the link is opened | API | Api/EmailConfirmationTests.cs |
| 6 | Link works once, made-up link refused | API | Api/EmailConfirmationTests.cs |
| 7 | Resend, same answer for an unknown address | API | Api/EmailConfirmationTests.cs |
| 8 | Link refused after 24 hours | API (added) | Api/SignInFailurePathTests.cs |
| 9 | Plain-text answer when no web address is set | API (added) | Api/SignInFailurePathTests.cs |
| 10 | Mail server down: account kept, resend works | API (added) | Api/SignInFailurePathTests.cs |
| 11 | Provider sign-in: create, reuse and link accounts, refuse takeover | API | Api/OidcLoginTests.cs |
| 12 | One-time code: single use, bound to its state | API | Api/OidcLoginTests.cs |
| 13 | One-time code expires after a minute | Unit | Api/LoginProvidersTests.cs |

## OAuth2: authorization, callback state, refresh, revocation

| # | Path | Level | Test file |
|---|------|-------|-----------|
| 14 | Authorization start with PKCE | API | Api/ConnectionStartTests.cs |
| 15 | Callback stores encrypted tokens | API | Api/ConnectionCallbackTests.cs |
| 16 | Unknown, missing, expired or replayed connection state | API | Api/ConnectionCallbackTests.cs |
| 17 | Provider errors on the connection callback | API | Api/ConnectionProviderErrorTests.cs |
| 18 | Consent refused, sign-in replay, login and connection states kept apart | API | Api/OidcLoginTests.cs |
| 19 | Provider errors on the sign-in callback | API (added) | Api/SignInFailurePathTests.cs |
| 20 | Expired sign-in state | API (added) | Api/SignInFailurePathTests.cs |
| 21 | Token refresh, rotation, transient failure | Unit | Api/TokenRefreshTests.cs, Api/GitHubConnectionTests.cs |
| 22 | Concurrent refreshes | Unit | Api/TokenRefreshRaceTests.cs |
| 23 | Refresh token revoked at the provider: needs_reconnect | API | Api/GitHubConnectionTests.cs |
| 24 | Reconnecting a needs_reconnect connection | API (added) | Api/SignInFailurePathTests.cs |

AREA has no route to disconnect or revoke a connection, so there is no such path to test.

## Hooks and delivery

| # | Path | Level | Test file |
|---|------|-------|-----------|
| 25 | One run per due tick, across replicas, none when disabled | Unit | Api/SchedulerDatabaseTests.cs, Engine/HookSchedulerTests.cs |
| 26 | Scheduled tick delivered and visible in the history | API (added) | Api/RunLifecyclePathTests.cs |
| 27 | An event is acted on once | API | Api/RunHistoryTests.cs |
| 28 | Reactions, references and condition branches | Unit | Engine/ReactionWorkerTests.cs |
| 29 | Connector delivery success and failure | Unit | Area.Connectors.*Tests/ |

## Engine: lifecycle, retries, dead-letter, replay

| # | Path | Level | Test file |
|---|------|-------|-----------|
| 30 | Manual run queued and listed, owner only | API | Api/RunHistoryTests.cs |
| 31 | Trigger retried, dead-lettered, replayed | API | Api/RunHistoryTests.cs |
| 32 | Replay refused for a run that is not failed or dead-lettered | API | Api/RunHistoryTests.cs |
| 33 | Reaction retried, then succeeds, earlier steps not repeated | API (added) | Api/RunLifecyclePathTests.cs |
| 34 | Reaction dead-lettered, replayed from the failed step | API (added) | Api/RunLifecyclePathTests.cs |
| 35 | Permanent reaction failure: failed, then replayed | API (added) | Api/RunLifecyclePathTests.cs |
| 36 | Worker dies mid-run: resumed after the lease | API (added) | Api/RunLifecyclePathTests.cs |

## Totals

36 paths: 30 through the API (11 of them added here), 6 by unit tests only, 0 uncovered.
This list was chosen by reading the code, not measured by a coverage tool.

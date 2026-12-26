# SEC-CRYPTO: OAuth tokens encrypted at rest

Evidence that the provider tokens a user links to AREA are never stored in clear.

## What is encrypted

| Column (`user_services`) | Content | Stored as |
|---|---|---|
| `access_token_enc` | provider access token | AES-256-GCM blob |
| `refresh_token_enc` | provider refresh token (nullable) | AES-256-GCM blob |
| `key_version` | version of the key used | integer, equal to the blob's first byte |

Blob layout, written by `TokenProtector` (`src/server/src/Area.Infrastructure/TokenProtector.cs`):

```
[key version: 1 byte][nonce: 12 bytes, random per encryption][ciphertext][GCM tag: 16 bytes]
```

The version byte is authenticated (GCM associated data). `TokenProtector.SetTokens` is the only code
that fills the token columns and `key_version`, so the two cannot disagree.

## Where the key is

- `TOKEN_ENCRYPTION_KEY` (environment) or `Area:TokenEncryption:Key` (configuration): base64 of 32 bytes,
  generated with `openssl rand -base64 32`. It is never in the database. `.env` is ignored by Git, but
  `.env.example` ships a demo key that is public: generate your own on any machine others can reach.
- When a database is configured and the key is missing, not base64, or not 32 bytes, the server
  refuses to start and says which variable to set. There is no default or random key: a random key
  would make every stored token unreadable after a restart.
- Losing the key means every user has to reconnect their services. Back it up apart from database dumps.

## Rotation

`TokenProtector` holds several keys by version. It always encrypts with the highest version and
decrypts with the version named in the blob, so v1 rows stay readable after v2 is added.

- `TOKEN_ENCRYPTION_KEY` (or `Area:TokenEncryption:Key`) is version 1.
- `Area:TokenEncryption:Keys:<version>` (environment: `Area__TokenEncryption__Keys__<version>`) adds the key
  of that version, from 1 to 255. A version defined twice, a version out of range or a malformed key stops
  the start, naming the setting.
- A row moves to the newest key when it is written again (a refresh, a reconnection), not before. The
  procedure and its limits are in [token-encryption-evidence.md](token-encryption-evidence.md).

## What is NOT encrypted, on purpose

- `external_account` (GitHub login, Gmail address): shown in the UI and part of a unique index.
- `scopes`, `expires_at`, `status`, `service_id`: needed to decide when to refresh or ask for a
  reconnect without opening the token.
- `refresh_tokens` (our own login sessions) is a different table and out of scope here.

A database dump therefore reveals which accounts a user linked and with which permissions, but no OAuth
token. A Discord webhook URL given as the `webhook_url` parameter of a reaction is a credential too, and it
is part of the workflow definition, in clear.

## Where this fits

How a token gets into `user_services`, how it is refreshed, and what happens (and does not happen) when a
service is disconnected or an account is deleted: see the documentation page *Identity linking and delegated
credentials* (`/developer/identity`, source `documentation/AREA/src/routes/developer/identity/+page.svelte`).

## Failure behaviour

Any altered byte, truncated blob, unknown version or blob from another key raises
`CryptographicException`; reading through `ReadAccessToken`/`ReadRefreshToken` wraps it in an
`InvalidOperationException` naming the service and the user. A corrupted or empty token is never returned.

## Measured proof

`src/server/tests/Area.Api.Tests/TokenProtectorTests.cs` (unit) and `TokenEncryptionDatabaseTests.cs`
(Integration, real PostgreSQL 19): round trip, two encryptions of one token differ, every single
flipped byte is refused, truncated blobs and blobs written by another key are refused, errors name service and user,
v1 rows read after rotation and rewritten as v2, keys configured by version, missing/malformed key stops
startup, and the raw `bytea` read with plain SQL contains neither token. `TokenLogTests` runs a reaction
and checks that no token value is logged. What was observed, and what is not covered, is in
[token-encryption-evidence.md](token-encryption-evidence.md).

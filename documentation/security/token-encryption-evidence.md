# SEC-CRYPTO evidence note

Evidence for the feature "OAuth tokens encrypted at rest". The blob layout, the columns and the key rules are
described in [token-encryption.md](token-encryption.md); this note does not repeat them, it says what was
observed and what is not covered. Observed on 2026-12-15, PostgreSQL 19 in the tests.

## Claim

1. The access and refresh tokens a user links to AREA reach the database only as AES-256-GCM ciphertext, and
   the key is not in the database.
2. No access-token or refresh-token value appears in the server logs while a reaction reads, refreshes and
   sends a stored token.
3. A second key can be added without invalidating the stored tokens: old rows still open, new rows are written
   with the newest key, and the blob says which one.

What the claim does not say is under [Limits](#limits). In particular, "encrypted at rest" protects a copy of
the database, not a compromised server.

## Attack scenario

- **A1, the database leaks.** Someone gets a dump, a backup or a read-only SQL account, and wants a token that
  calls GitHub or Gmail as the user.
- **A2, the logs leak.** Someone reads the server's logs, which are usually shared more widely than the
  database, and wants the same token.
- **A3, a stored blob is edited.** Someone with write access to the database changes bytes of a blob, or swaps
  one user's blob for another's, to make the server accept something it did not write.

## Reproduction procedure

Against a running stack (`cp .env.example .env`, `docker compose up --build`, then connect a service on the
Services page), with `<token>` the value the provider issued:

```sh
# A1: what the database holds, and whether the token is in it
docker compose exec db psql -U area -d area -c \
  "SELECT service_id, key_version, length(access_token_enc), encode(access_token_enc, 'hex') FROM user_services"
docker compose exec db psql -U area -d area -c \
  "SELECT count(*) FROM user_services WHERE position(convert_to('<token>', 'UTF8') in access_token_enc) > 0"

# A2: the logs of a run that used the token
docker compose logs server | grep -cF '<token>'
```

For A3, change one byte of `access_token_enc` with an `UPDATE` and trigger a reaction of that service.

The automated version needs no provider account: the tests below plant known token values, run the same
reads, and fail if a value shows up.

## Observed evidence

- The raw `bytea` of a stored row, read with plain SQL around EF Core, starts with the byte that
  `key_version` holds and contains neither the access nor the refresh token (`TokenEncryptionDatabaseTests`).
  By the layout its length is the token's plus 29 bytes (version, 12-byte nonce, 16-byte tag); no test
  asserts the length.
- A run of the Gmail reaction on a real PostgreSQL, with the stored token about to expire, refreshed it
  through the provider's token endpoint, sent the mail with `Authorization: Bearer <fresh token>`, and
  succeeded. The captured logs, at `Trace` level for every category, are not empty and mention `gmail`, and
  none holds the four token values involved: stored access, stored refresh, fresh access, fresh refresh
  (`TokenLogTests`).
- The same run with Gmail answering `401` ends with the step `failed`, and the logs, which now include the
  exception, still hold none of the four values.
- With keys 1 and 2 configured, a row written under key 1 was read back, rewritten, and then stored with
  first byte 2 and `key_version` 2 (`TokenEncryptionDatabaseTests`, `TokenProtectorTests`).
- Current result: `TokenProtectorTests` 24, `TokenEncryptionDatabaseTests` 2, `TokenLogTests` 2, all passing;
  the whole `Area.Api.Tests` project passes with them.

## Protection mechanism

- AES-256-GCM through `System.Security.Cryptography.AesGcm`, the version byte authenticated, in
  `TokenProtector` (`src/server/src/Area.Infrastructure/TokenProtector.cs`). Layout and columns:
  [token-encryption.md](token-encryption.md).
- The key comes from the environment or configuration and the server refuses to start without one when a
  database is configured.
- Rotation: `TOKEN_ENCRYPTION_KEY` (or `Area:TokenEncryption:Key`) is key version 1; every entry of
  `Area:TokenEncryption:Keys:<version>` (environment: `Area__TokenEncryption__Keys__<version>`) is the key of
  that version, 1 to 255. The highest version is the one that encrypts, all of them decrypt. A version
  defined twice, a version outside 1 to 255, or a key that is not 32 bytes of base64 stops the start, and the
  message names the setting, never the value.
- Logs: there is no redaction layer. The server's code does not log token values, and `TokenLogTests` is what
  keeps it that way. EF Core's sensitive-data logging is not enabled.

To rotate: generate a key (`openssl rand -base64 32`), add it as the next version next to the existing one,
restart. Watch the rows move with `SELECT key_version, count(*) FROM user_services GROUP BY 1`.

## Verification

The attacks above, replayed against the protected product (the unit tests need nothing, the other two need
Docker):

```sh
dotnet test src/server/Area.sln -c Release --filter \
  "FullyQualifiedName~TokenProtectorTests|FullyQualifiedName~TokenEncryptionDatabaseTests|FullyQualifiedName~TokenLogTests"
```

| Attack | Replayed by | Result |
|---|---|---|
| A1, read the stored token | `The_token_columns_hold_ciphertext_only` | neither token is in the bytes; the application still reads both back |
| A1, with a key the server does not have | `A_truncated_blob_or_one_from_another_key_is_refused`, `Dropping_the_old_key_makes_the_old_payloads_unreadable` | refused: `CryptographicException` from `Decrypt`, `InvalidOperationException` from `ReadAccessToken` |
| A2, read the logs | `A_full_reaction_leaves_no_access_token_in_the_logs`, `A_reaction_the_provider_refuses_leaves_no_access_token_in_the_logs` | none of the four values is logged, success or refusal |
| A3, edit or truncate a blob | `Every_flipped_byte_is_refused`, `A_truncated_blob_or_one_from_another_key_is_refused`, `A_failed_read_names_the_service_and_the_user` | every single flipped byte is refused, the error names the service and the user, nothing partial is returned |
| Rotation, old payload | `A_payload_written_with_the_old_key_opens_once_a_second_key_is_configured`, `A_row_written_with_the_old_key_opens_after_a_rotation_and_is_rewritten_with_the_new_one` | opens |
| Rotation, new payload | `A_fresh_payload_is_written_with_the_active_key_and_carries_its_version` | first byte and `key_version` are the active version; the old key alone cannot open it |
| Rotation, one key only | `With_one_key_configured_it_is_the_active_key_and_there_is_nothing_to_rotate` | version 1, unchanged behaviour |

The log test is checked against its own failure: add `logger.LogDebug("{Token}", fresh.AccessToken)` after the
refresh call in `ConnectionTokens.RefreshAsync` and both `TokenLogTests` fail with the value found in the
logs. Without it, the test could be green because nothing was captured; it also asserts that the token did
reach the provider call and that the capture is not empty.

## Limits

- **The key sits next to the application.** Whoever can read the server's environment or memory, or run code
  in it, has the key and the plaintext tokens. This protects a copy of the database, a backup or a volume,
  not a compromised server.
- **The demo key is public.** `.env.example` is committed and held a working `TOKEN_ENCRYPTION_KEY`, and
  `docker-compose.yml` uses whatever `.env` says. A deployment that did not regenerate it is encrypted with a
  key anyone holding the repository has. "The key is not in Git" is true only for keys generated by the
  deployer: the example value was a real working key, in the repository since it was added, and it is worth
  nothing to a new installer now that the shipped example is empty and generating a key is required.
- **Not every credential is encrypted.** A Discord webhook URL, which is a credential, can be given as the
  `webhook_url` parameter of the `discord.send_webhook_message` reaction. It is then part of the workflow definition and of the run
  snapshots, in clear. SEC-CRYPTO covers the tokens of `user_services`, nothing else. `external_account`,
  `scopes`, `expires_at` and `status` are readable on purpose.
- **The log test covers one path.** It plants four values and looks for them as is, in the Gmail reaction
  with a stored connection, refresh included. It does not cover the connection callback, the login with an
  external provider, the polling of triggers, the Discord and ntfy reactions, or a token logged in another
  encoding (base64, hex, truncated). The logs of PostgreSQL itself are not captured.
- **No re-encryption.** A row moves to the newest key only when it is written: a refresh, or a reconnection.
  A token with no `expires_at` is never refreshed, so it stays on its key until the user reconnects. A key
  must not be removed while `key_version` still counts rows on it: those rows become unreadable and their
  owners have to reconnect.
- **No decrypt-only phase.** The newest version is active as soon as it is configured. With several server
  instances, one that has the new key writes rows the others cannot open until they restart with it too;
  with the single instance of `docker-compose.yml` this does not arise.
- **Docker Compose passes one key.** The server's `environment` in `docker-compose.yml` lists
  `TOKEN_ENCRYPTION_KEY` only, so a second key needs an `Area__TokenEncryption__Keys__2` line added there.
  The repository does not ship it.
- **Without a database the server starts without a key.** No token can be stored in that mode.
- **No test of the key outside the process.** Nothing here checks how the deployer stores or backs up the key;
  losing it still means every user reconnects.

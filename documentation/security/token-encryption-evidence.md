# SEC-CRYPTO evidence note

Evidence for the feature "OAuth tokens encrypted at rest". The blob layout, the columns and the key rules are
described in [token-encryption.md](token-encryption.md); this note does not repeat them, it says what was
observed and what is not covered. Re-checked on 2026-12-20, PostgreSQL 19 in the tests.

**What "observed" means here.** On 2026-12-20 the machine held two PostgreSQL 19 databases of an AREA stack with
the schema applied and **no API in front of them** (the server containers were stopped or never started), and
`user_services` had **0 rows** in both. So no token could be written, read, tampered with or logged on a running
stack, and nothing in this note claims it was. What follows is separated into three kinds of evidence: *measured
live* (a command against the running containers), *shown by a test* (an automated test on a throwaway PostgreSQL
19, run again on 2026-12-20), and *read in the code* (no test, no live run). The table at the top of
[Observed evidence](#observed-evidence) gives the kind for each of the six criteria of the ticket.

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

For A3, flip one bit of one byte of `access_token_enc` (the byte at offset 20 here, inside the ciphertext), trigger
a reaction of that service, then put the row back. **This procedure was not run for this note**, because no API was up:

```sh
# 1. keep the original value (hex), 2. flip one bit of byte 20, 3. run a reaction of that service, 4. restore
docker compose exec db psql -U area -d area -At -c \
  "SELECT encode(access_token_enc, 'hex') FROM user_services WHERE id = '<id>'"
docker compose exec db psql -U area -d area -c \
  "UPDATE user_services SET access_token_enc = set_byte(access_token_enc, 20, get_byte(access_token_enc, 20) # 1) WHERE id = '<id>'"
docker compose logs server | grep -F 'Cannot decrypt'
docker compose exec db psql -U area -d area -c \
  "UPDATE user_services SET access_token_enc = decode('<hex from step 1>', 'hex') WHERE id = '<id>'"
```

The automated version needs no provider account: the tests below plant known token values, run the same
reads, and fail if a value shows up.

## Observed evidence

### The six criteria of the ticket

| # | Criterion | What is true | Kind of evidence |
|---|---|---|---|
| 1 | What a dump exposed before encryption | **Not reproducible.** No commit ever stored a provider token in clear, so there is no "before" to quote. | read in the history |
| 2 | Ciphertext visible in the database | The raw `bytea` of a stored row holds neither token and starts with the key version. Not read from a running database: the two that were up had 0 rows. | test; live **not shown** |
| 3 | Key outside source, repository and database | **Partly met.** Not in the database (measured) and not in the code. A **demo key is committed** in `.env.example`; a key the deployer generates is outside the repository. | live (database containers) + read |
| 4 | No token in the logs of a full run | No value of the four involved is logged by a Gmail reaction that reads, refreshes and sends, nor when the provider refuses. **No service of the newer set is on this branch** (no Notion), so that path was not exercised. | test; live **not shown** |
| 5 | Key rotation, with data written under the old key | With keys 1 and 2 configured an old row opens and is rewritten under key 2. If the old key is dropped or replaced, old rows are unreadable and the user must reconnect; nothing tells them so. | test + read |
| 6 | A stored token with one altered byte is refused | Every single flipped byte of a blob is refused, and the read names the service, the user and what to do. The reaction stops as `reconnect_required` and the row is flagged `needs_reconnect`. Flipping a byte of a stored blob and running a reaction is shown on a test PostgreSQL by `An_unreadable_access_token_stops_the_reaction_as_a_reconnection` (passed). **Scope:** an altered byte is refused; a whole blob copied from one row to another is **not**, because the row is not bound to the ciphertext (see [Limits](#limits)). | test (blob, row, copy) + read (engine) |

#### Criterion 1: what a dump exposed before encryption

```
$ git log --reverse --format='%h %ad %s' --date=short -S"AccessTokenEnc"
        # eight hits in all; each subject's bracketed tag is elided here, and the four later
        # commits are listed by hash and date only
237006f 2026-12-06 ... Feat: add the EF Core data layer with the validated PostgreSQL schema
e3d7428 2026-12-06 ... Feat: create the database from migrations at startup
c551794 2026-12-12 ... Feat: encrypt provider tokens at rest with a versioned key
ecd517d 2026-12-12 ... Feat: OAuth2 authorization-code flow with PKCE and per-service connections
f488b61 2026-12-13, 21e2c46 2026-12-14, 7183d01 2026-12-14, d0856ef 2026-12-15
```

The column was declared as `bytea` from the first schema proposal (`explorations/db/schema.sql` at 92cafe8:
`access_token_enc bytea NOT NULL -- AES-GCM, key outside the database`). The entity (`UserService.AccessTokenEnc`, a
`byte[]`) and its migration came on 2026-12-06 and nothing wrote to them. `TokenProtector` landed in c551794, and
the first code that stores a token, the OAuth flow, in ecd517d about forty minutes later. The four later commits are
a regenerated model snapshot, an offline demo provider added and then removed, and the security notes: none of them
writes the column, and on this branch `TokenProtector.SetTokens` is still the only code that assigns
`AccessTokenEnc`, from its `Encrypt`. There was never a plaintext column, and no dump of a database from this
repository ever held a clear token. The sentence "a dump used to expose the token" is therefore **not made**.

What a dump exposes today, by the layout in [token-encryption.md](token-encryption.md) and not measured on a stored
row: `access_token_enc` and `refresh_token_enc` are `1 + 12 + n + 16` bytes (`n` the UTF-8 length of the token),
the first byte equal to `key_version`; `external_account`, `scopes`, `expires_at` and `status` are readable.

#### Criterion 2: ciphertext in the database

Looked for a stored row on the machine first:

```
$ docker exec -e PGOPTIONS='-c default_transaction_read_only=on' area-db-1 \
    psql -U area -d area -At -c "select to_regclass('user_services') is not null" -c "select count(*) from user_services"
t
0
```

The second database that was up gave the same two lines (`t`, `0`). With no API to link a service, there was no row to
read, and **nothing was written** to either database. The check below is the automated one, which reads the row
as PostgreSQL stores it, around EF Core:

```
Passed TokenEncryptionDatabaseTests.The_token_columns_hold_ciphertext_only [1 s]
```

It plants `gho_AccessTokenThatMustNeverBeStoredInClear` and a refresh token, reads `access_token_enc`,
`refresh_token_enc` and `key_version` with a plain `NpgsqlCommand`, asserts that neither token nor the fragment
`TokenThatMustNever` is in the bytes (read as Latin-1), that the first byte is `1` and `key_version` is `1`, and
that `ReadAccessToken` / `ReadRefreshToken` still return both tokens.

#### Criterion 3: where the key is

```
$ docker inspect area-db-1 --format '{{range .Config.Env}}{{println .}}{{end}}' | grep -c '^TOKEN_ENCRYPTION_KEY'
0
$ docker inspect <second database container> --format '...same...' | grep -c '^TOKEN_ENCRYPTION_KEY'
0
```

Searching the working tree for `TOKEN_ENCRYPTION_KEY` (ripgrep, which skips the ignored `.env`) finds the variable
name in documentation, code and tests, the line
`TOKEN_ENCRYPTION_KEY: ${TOKEN_ENCRYPTION_KEY:?set TOKEN_ENCRYPTION_KEY in .env (openssl rand -base64 32)}` in
`docker-compose.yml` under the `server` service only, and one line in `.env.example` that holds a value: 44
characters of base64, which decode to the 32 bytes the key must be. It is a demo value and the file's header says
so; the value itself is not repeated here.

- **In the database: no.** The `db` service of `docker-compose.yml` is not given the variable, and it is absent from
  the environment of the two database containers (above). The tests use keys of their own, not the demo one.
- **In the repository: yes, for the demo key.** `.env.example` carries a working key since b82fb13 (2026-12-13, "a
  fresh clone starts with one copy of .env"); c551794 had shipped it empty. It stays in the history even if the line
  changes. The file's own header says the values are demo values, committed to Git. The criterion "outside the
  repository" holds for a key generated by the deployer (`openssl rand -base64 32` in `.env`, ignored by Git:
  `.gitignore` lists `.env`), and does not hold for a stack started from `.env.example` as it is.
- **Where the process gets it.** `docker compose` reads `.env`, hands `TOKEN_ENCRYPTION_KEY` to the `server`
  container's environment, and `TokenProtector.FromConfiguration` reads it at start, from the configuration
  (`Area:TokenEncryption:Key`) or from that variable, registered in `Area.Infrastructure/ServiceCollectionExtensions.cs`.
  Without it the server does not start, and `docker compose` refuses to run. **Not observed on a live server
  process**: none was running. The refusal to start is covered by `The_server_does_not_start_with_a_database_and_no_key`
  and `A_missing_or_malformed_key_says_what_to_fix`.
- **Provisioning is documented** in `.env.example`, [token-encryption.md](token-encryption.md) and, since this note,
  in `src/server/README.md`.

#### Criterion 4: the logs of a run

```
Passed TokenLogTests.A_full_reaction_leaves_no_access_token_in_the_logs [414 ms]
Passed TokenLogTests.A_reaction_the_provider_refuses_leaves_no_access_token_in_the_logs [2 s]
```

The captured host output of the same run shows the reaction going out, with no token in the line:

```
info: Area.Engine.Runs.RunWorker[0]
      Run fd9796f0-... of area 84f12fde-...: 1 event(s) acted on out of 1 polled.
info: System.Net.Http.HttpClient.gmail.ClientHandler[100]
      Sending HTTP request POST https://gmail.googleapis.com/gmail/v1/users/me/messages/send
info: System.Net.Http.HttpClient.gmail.ClientHandler[101]
      Received HTTP response headers after 0.1235ms - 200
```

The test looks for the four values (stored access, stored refresh, fresh access, fresh refresh) in the captured logs
at `Trace` level for every category, and fails if one is there. **Gmail is the only service on this path.** The
ticket asks for a service of the newer set (Notion): none is on this branch (the word does not occur in
the working tree), so the log path of a newer service was not exercised and the criterion is not shown for it.
The other gaps are under [Limits](#limits). No full workflow was run against the real stack and its logs grepped.

#### Criterion 5: rotation, and what happens to old data

Read in `TokenProtector` and shown by tests:

- **A key is added** (`TOKEN_ENCRYPTION_KEY` stays version 1, `Area__TokenEncryption__Keys__2` is added): rows written
  under 1 still open, new writes use 2 and carry it as first byte and `key_version`
  (`A_row_written_with_the_old_key_opens_after_a_rotation_and_is_rewritten_with_the_new_one`,
  `A_payload_written_with_the_old_key_opens_once_a_second_key_is_configured`, both passed).
- **The old key is dropped, or `TOKEN_ENCRYPTION_KEY` is overwritten with a new value** (the blob still says version
  1, the key behind version 1 is no longer the one that wrote it): the GCM tag does not verify, `Decrypt` throws
  `CryptographicException`, and `ReadAccessToken` rethrows it as `TokenUnreadableException`: `The access token of
  service '<id>' for user <guid> cannot be read; connect this service again from the Services page.`
  (`Dropping_the_old_key_makes_the_old_payloads_unreadable`, `A_truncated_blob_or_one_from_another_key_is_refused`,
  both passed). **Existing connections are lost.**
- **What the user must do**, read in `OAuthFlow.SaveAsync` and not covered by a test: connect the service again on
  the Services page. The save is an upsert on user, service and account; `OldRefreshToken` swallows the unreadable
  refresh token instead of failing, and `SetTokens` rewrites the row under the newest key with `status` `active`.
- **What the application does meanwhile**, read in `ConnectionTokens`, `StoredConnection` and
  `RetryPolicy.Classify`: an unreadable blob is treated like a refused grant. `ConnectionTokens` flags the row
  `needs_reconnect` with the same compare-and-swap a refused refresh uses, keeps the blobs so the account can still
  be named, and throws `ReconnectRequiredException`; `StoredConnection` reports it as the permanent node failure
  `reconnect_required`, so the run stops on its first attempt instead of spending `RetryOptions.MaxAttempts`
  (4 by default). Shown end to end on a real PostgreSQL by
  `An_unreadable_access_token_stops_the_reaction_as_a_reconnection` and
  `An_unreadable_refresh_token_asks_for_a_reconnection_before_calling_the_provider` (both passed): the run is
  `failed` with `reconnect_required`, the row is `needs_reconnect`, and neither the provider nor GitHub is called.
- **Compose cannot rotate unmodified**: it passes `TOKEN_ENCRYPTION_KEY` only (see Limits).

#### Criterion 6: one altered byte

```
Passed TokenProtectorTests.Every_flipped_byte_is_refused [1 ms]
Passed TokenProtectorTests.A_truncated_blob_or_one_from_another_key_is_refused [< 1 ms]
Passed TokenProtectorTests.A_failed_read_names_the_service_and_the_user [< 1 ms]
```

`Every_flipped_byte_is_refused` flips one bit (`^= 0x01`) of **every** byte of a blob, version byte, nonce,
ciphertext and tag, and asserts a `CryptographicException` each time. `A_failed_read_names_the_service_and_the_user`
does it on a `UserService` row through `ReadAccessToken` and asserts the `InvalidOperationException` names `github`
and the user. `Decrypt` throws before the plaintext is decoded, so no partial token is returned.

The second half of A3, swapping one row's blob for another's, was measured rather than argued:
`A_blob_copied_from_another_row_opens_because_the_row_is_not_authenticated` encrypts a token for one row, writes the
blob onto a second row of another user and another service, and reads it back. The copy opens and gives the first
row's token. `Encrypt` authenticates the version byte and nothing else, so neither the user, nor the service, nor the
row is bound to the ciphertext: the protection covers the **content** of a stored token against modification, not
its **origin**. The layout is what it is on this branch and the branch does not change it; the consequence is under
[Limits](#limits).

Not shown: a byte flipped **in PostgreSQL** (procedure above) followed by a reaction. No test composes the SQL
edit, `ConnectionTokens` and the engine, and no live stack was available. What the engine does with the failure is
the behaviour described under criterion 5, read from the code.

### Other observations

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
- Current result, run again on 2026-12-20 on the .NET 10 SDK, in the image `src/server/Dockerfile` builds
  with, and with the filter given under [Verification](#verification): `Total tests: 29`, `Passed: 29`
  (`TokenProtectorTests` 25, `TokenEncryptionDatabaseTests` 2, `TokenLogTests` 2). The same build taken as a
  whole, every `Area.Api.Tests` test against a real PostgreSQL, ends `Failed: 0, Passed: 295`. That output also
  holds one `fail:` line from EF Core, a `SELECT ... FROM "__EFMigrationsHistory"` on the empty throwaway
  database just before `InitialCreate` is applied; it is the migration check, not a test failure.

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
| A3, move a whole blob to another row | `A_blob_copied_from_another_row_opens_because_the_row_is_not_authenticated` | **not refused**: the copy opens and returns the source row's token, because the associated data is the version byte alone |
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
- **A blob copied to another row still opens.** The only associated data is the version byte, so a blob taken from
  one user's row and written into another's, under the same key, decrypts: the user and the service are not bound to
  the ciphertext. A3 as worded above (swapping one user's blob for another's) is **not** refused; only a modified
  or truncated blob is. Read in `TokenProtector.Encrypt` and `TokenProtector.Decrypt`, and shown by
  `A_blob_copied_from_another_row_opens_because_the_row_is_not_authenticated`, which writes one row's blob onto
  another row and reads the source token back. Binding the row to the ciphertext would mean putting the user and the
  service in the associated data, and that changes what is stored: not on this branch.
- **A token that cannot be decrypted is reported as a reconnection.** The step fails once as `reconnect_required`,
  the row goes to `needs_reconnect` and keeps its blobs, and the sentence the run carries names the service, the
  user and the Services page (criterion 5).
- **The demo key is in the history.** Changing the line in `.env.example` does not take the old value out of Git.
- **No run on a live stack.** No API was running, so the criteria 2, 4 and 6 rest on tests on a throwaway
  PostgreSQL, not on a database of a running AREA stack, and the altered-byte procedure under
  [Reproduction procedure](#reproduction-procedure) has not been run end to end.
- **No test of the key outside the process.** Nothing here checks how the deployer stores or backs up the key;
  losing it still means every user reconnects.

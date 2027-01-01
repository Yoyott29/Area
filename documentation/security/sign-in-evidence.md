# SEC-AUTH evidence note (server half)

Evidence for the feature "sign-in is rate limited and returns only to a configured page", server half. The
routes, the settings and the callback keys are described in
[the server README](../../src/server/README.md); this note does not repeat them, it says what was observed and
what is not covered. Observed on 2026-12-20, PostgreSQL 19 in the tests, and completed on 2027-01-01 by the app's
return address (card S23). What belongs to the phone itself - how it opens the provider page, its PKCE and its
token storage - stays in the mobile ticket and is not touched here.

## Claim

1. `POST /auth/login`, `POST /auth/register`, `POST /auth/oidc/token`, `GET /auth/oidc/{provider}/start` and
   `GET /auth/oidc/callback` accept at most 10 requests per minute from one client address, counted separately
   for each endpoint. The next request gets `429`, a `Retry-After` header and the usual problem body with the
   code `rate_limited`. The number and the window are configuration.
2. By default the client address is the address of the connection. `X-Forwarded-For` is read only when an
   operator turns it on, so a client cannot give itself a fresh limit by writing that header.
3. The page the browser returns to after an identity provider is server configuration, checked when the server
   starts, and no request can supply or change it.
4. A sign-in asked for as `GET /auth/oidc/{provider}/start?client=mobile` ends at the app address the server has
   configured (`Area:Mobile:LoginCallbackUrl`, checked at start like a web entry), and nothing else moves: the web
   flow keeps its page, PKCE and `state` are untouched, and `POST /auth/oidc/token` stays the route for both
   clients. With no app address configured that start answers `409`, an unknown client name `400`.

What the claim does not say is under [Limits](#limits). In particular, "no request chooses the return address"
means the callback always goes to a configured address: the extra entries of the list are checked, never
selected, and a request picks only between the web page and the app address, by name and never by URL.

## Attack scenario

- **A1, guessing.** A script posts passwords for a known email to `/auth/login`, or creates accounts in bulk
  at `/auth/register`, as fast as the server answers.
- **A2, a fresh address on every request.** The same script writes a different `X-Forwarded-For` on each
  request, hoping the server counts that instead of the connection.
- **A3, a sign-in that ends on another page.** Someone wants the browser, which carries the one-time code in
  the URL fragment, to land on a page they control: by adding a return address to the callback request, or
  because the configured address is not one the operator meant.

## Reproduction procedure

Against a running stack (`cp .env.example .env`, `docker compose up --build`):

```sh
# A1: twelve wrong passwords from one address; the limit is 10 per minute
for i in $(seq 1 12); do
  curl -s -o /dev/null -w '%{http_code} ' -X POST http://localhost:8080/auth/login \
    -H 'Content-Type: application/json' -d '{"email":"nobody@example.com","password":"wrong-password"}'
done; echo
# A1, the refusal in full
curl -si -X POST http://localhost:8080/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"nobody@example.com","password":"wrong-password"}' | head -n 20
# A2: the same, with a different forwarded address each time
for i in $(seq 1 12); do
  curl -s -o /dev/null -w '%{http_code} ' -X POST http://localhost:8080/auth/login \
    -H "X-Forwarded-For: 198.51.100.$i" -H 'Content-Type: application/json' \
    -d '{"email":"nobody@example.com","password":"wrong-password"}'
done; echo
```

These commands were not run against a stack for this note: the checks below are the automated version, which
needs no provider account and runs the same requests through the real pipeline. For A3, the test sends the
callback an extra query parameter naming another site and reads where the redirect points.

## Observed evidence

Before the change, measured on `dev`: the API had no rate limiting at all (the only `RateLimit` matches are
the connectors reading GitHub and Gmail answers), and nothing in `Program.cs` or `Cors.cs` read
`X-Forwarded-For`. The sign-in callback redirected to one address, `Area:Web:LoginCallbackUrl`, which was
already required to be an absolute http(s) URL but could be plain `http` on any host.

After the change, in `src/server/tests/Area.Api.Tests`, through the real pipeline on PostgreSQL 19:

- With the limit set to 3, each of the six endpoints answered its first three requests with something other
  than 429 and the fourth with `429` (`AuthRateLimitTests`).
- The refusal had content type `application/problem+json`, `"status": 429` and `"code": "rate_limited"`.
  `Retry-After` was present once, a whole number between 1 and the 60-second window, and the `detail` text
  named the same number of seconds. For a request sent with the web client's `Origin`, the 429 carried
  `Access-Control-Allow-Origin` and an `Access-Control-Expose-Headers` that includes `Retry-After`.
- With the forwarded header trusted, an address that had used its three requests got 429 and another address
  got the ordinary 401 of a wrong login. With it not trusted (the default), a fourth request that wrote a new
  `X-Forwarded-For` was still refused. With it trusted, varying only the left-hand entries did not help, and a
  different last entry did. Two addresses inside one IPv6 `/64` share a budget, and one IPv4 address keeps
  one budget whether the socket answers as IPv4 or as IPv4-mapped IPv6 (`AuthRateLimitOptionsTests`).
- After `/auth/login` was used up, `/auth/register` still answered (400, bad body): each endpoint has its own
  budget. Twelve rounds of `/about.json` (200), `/health` (never 429), `/areas` (401) and
  `/auth/oidc/providers` (200) after that, from the same address, were never limited.
- With a 2-second window, a refused address was served again 2.5 seconds later. With blank settings, which is
  what `docker-compose.yml` passes when `.env` has nothing, 10 logins were answered and the 11th was refused.
  A limit of `0` stopped the host from building and the exception chain named `RateLimiting:Auth:PermitLimit`.
- A valid list of two callback URLs started the server and `LoginProviders` held both. A list with a
  plain-`http` entry on a real host name stopped the start, and the exception chain named the provider
  (`'fake'`) and the value. Eleven bad entries (among them text that is not a URL, a relative path, no host,
  `javascript:`, `ftp:`, `http` on a network address, `localhost.example.com`, `127.0.0.1.example.com` and a
  userinfo part that makes `http://***@evil.example` look local) each stopped the start from the single
  setting and from the list, with the provider, the setting and the value in the message
  (`LoginCallbackAllowListTests`).
- The callback, sent `return_to`, `returnUrl`, `redirect_uri`, `next` or `web_callback` pointing at another
  site, redirected to the configured page every time, with no query string and nothing of the other site in
  the address, both on success and on an error. A `return_to` on the start request, naming an address that is
  in the allow list, changed nothing either (`LoginCallbackRedirectTests`).
- Current result, on the branch that gives the app its own return address: `Area.Api.Tests` 425 passed, 0 failed,
  the five other test projects at 0 failed (Discord 42, GitHub 79, Connectors 169, Core 85, Engine 144),
  `dotnet build Area.sln -c Release -warnaserror` at 0 warnings and `dotnet format Area.sln
  --verify-no-changes` clean, all in the SDK image the Dockerfile uses. Measured on a copy of the tree with no
  build output in it, and once more with `--no-incremental`: same 0 warnings, so nothing is hidden by an
  incremental build.

## Protection mechanism

- **The limit.** A fixed window of 60 seconds with 10 permits, per client address and per route
  (`AuthRateLimitOptions` and `AuthRateLimiting` in `src/server/src/Area.Api/AuthRateLimiting.cs`). Ten a
  minute is far above a person mistyping a password and holds a script to 600 attempts an hour per address. A
  queue is not used: a request over the limit is refused at once.
- **Where it applies.** ``.RequireRateLimiting("auth")` on exactly six routes, in `AuthEndpoints.cs` and
  `OidcEndpoints.cs`. The middleware is added by `Program.cs`, after CORS (so the browser can read the
  refusal) and before authentication (so a refused request costs no token read). Routes without the mark are
  not looked at.
- **What the client sees.** `AuthRateLimiting.Reject`: status 429, header `Retry-After` in whole seconds (at
  least 1), and the body built by the same `OidcEndpoints.Problem` as the other sign-in rejections:
  `application/problem+json` with `status`, `detail` and `"code": "rate_limited"`. `Cors.cs` exposes
  `Retry-After` so the web client, which is on another origin than the API, can read it.
- **Proxy case.** `RateLimiting:TrustForwardedFor` (environment `RateLimiting__TrustForwardedFor`, `.env`
  variable `AUTH_RATE_LIMIT_TRUST_FORWARDED_FOR`), default `false`. Off, `AuthRateLimiting.ClientKey` counts
  the connection address. On, it counts the last `X-Forwarded-For` entry, the one a single proxy in front of
  the API appends: the entries to its left are written by the client. A last entry that is not an address
  falls back to the connection address, never to an earlier entry. An IPv6 client is counted as its `/64`,
  because one subscriber holds a whole `/64` and could otherwise rotate the low bits, and an IPv4-mapped
  address is counted as its IPv4 form so a dual-stack socket does not hand out two budgets.
- **The one knob an operator flips behind a proxy:** `AUTH_RATE_LIMIT_TRUST_FORWARDED_FOR=true`, and only
  when the API cannot be reached except through that proxy. Documented in `.env.example`,
  `docker-compose.yml` and `src/server/README.md`.
- **What runs by default in the shipped stack.** `false`. `docker-compose.yml` starts no proxy: the web client
  calls the API directly on port 8080, so the connection address is the right thing to count and a forged
  header is ignored. What address Docker shows the container for a browser on the same machine was not
  measured; if it shows every client as the bridge gateway, they share one limit.
- **The callback target.** `LoginProviders` (`src/server/src/Area.Infrastructure/OAuth/LoginFlow.cs`) reads
  `Area:Web:LoginCallbackUrl` (unchanged, still enough alone) and `Area:Web:LoginCallbackUrls` (comma-
  separated, or indexed entries). Every entry is checked when the providers are built: absolute, and `https`,
  or `http` on `localhost` or `127.0.0.1`; duplicates are collapsed. A bad entry throws, which stops the
  start, with a message that names the providers, the setting and the value. The callback redirects to
  `LoginProviders.WebCallbackUrl`, the first allowed entry, and its handler reads only `code`, `state` and
  `error` from the request.
- **The app's address, for a sign-in the app asked for.** `Area:Mobile:LoginCallbackUrl` is a fourth setting,
  optional, and checked at start with one addition over a web page: a scheme of its own is accepted when it has a
  host and carries no user info and no fragment, so `area://login/callback` passes and `javascript:alert(1)` does
  not. An app scheme stays refused in the web list, so the web rule is not loosened. `StartLogin` records the
  client with the state (`oauth_states.client`, a nullable column added by the `MobileLoginClient` migration) and
  `CompleteLogin` sends the result to that client's address; a state that is unknown, spent, or a service
  connection counts as web. Nothing in the request carries an address (`LoginClients.Normalize` reads `web` and
  `mobile` only, blank means web, anything else is refused before a state is written).

## Verification

The attacks above, replayed against the protected product (the unit tests need nothing, the others need
Docker):

```sh
dotnet test src/server/Area.sln -c Release --filter \
  "FullyQualifiedName~AuthRateLimit|FullyQualifiedName~LoginCallback|FullyQualifiedName~MobileLogin"
```

| Attack | Replayed by | Result |
|---|---|---|
| A1, guess at any of the six endpoints | `Each_authentication_endpoint_is_refused_after_the_configured_number_of_requests` | refused with 429 once the budget is spent |
| A1, what the guesser is told | `A_refused_request_carries_the_problem_body_the_code_and_a_retry_after`, `The_web_client_can_read_the_refusal_and_its_retry_after_across_origins` | 429, `rate_limited`, `Retry-After`, readable cross-origin |
| A1, a legitimate user next door | `Another_client_address_is_not_affected_when_the_proxy_header_is_trusted`, `Each_endpoint_has_its_own_budget`, `The_other_routes_are_never_limited` | other addresses, other endpoints and other routes keep working |
| A1, waiting it out | `The_budget_comes_back_when_the_window_ends` | served again after the window |
| A2, write a fresh address each time | `By_default_a_client_cannot_escape_the_limit_by_writing_its_own_forwarded_address`, `With_the_proxy_header_trusted_only_the_entry_the_proxy_appended_counts`, and the `ClientKey` cases of `AuthRateLimitOptionsTests` (including an IPv6 `/64`) | refused by default; with the knob on, only the proxy's entry is counted |
| A3, a return address in the request | `A_return_address_in_the_request_is_ignored_on_success`, `A_return_address_in_the_request_is_ignored_on_an_error_too`, `A_return_address_in_the_start_request_changes_nothing_either` | the redirect points at the configured page, whatever the request carries |
| A3, an unsafe configured address | `A_bad_entry_stops_the_start_with_a_message_naming_the_provider_the_setting_and_the_value`, `A_malformed_list_refuses_the_start_with_a_message_that_names_the_provider_and_the_value` | the server does not start, and says which value |
| A3, the app asks for its own address | `An_app_scheme_an_https_link_and_a_local_http_address_are_accepted`, `An_app_scheme_stays_refused_for_a_web_page_so_the_existing_rule_is_not_loosened` (unit) | the app address is accepted, checked at start, and a web page keeps the stricter rule |
| A3, where the app lands | `A_mobile_sign_in_ends_at_the_app_address_and_its_code_buys_a_token`, `A_mobile_sign_in_that_failed_lands_on_the_app_address_too`, `A_web_state_and_a_mobile_never_take_each_others_address`, `A_sign_in_started_without_a_client_still_ends_at_the_web_page` (need Docker) | a sign-in started with `client=mobile` returns to the app address on success and on failure, a web sign-in is unchanged, and neither takes the other's address |
| A3, what a request may name | `An_unknown_client_is_refused_and_starts_nothing`, `A_server_with_no_app_address_answers_mobile_with_409_and_serves_web_as_usual`, `Only_two_client_names_are_read_and_an_empty_one_means_web` | an unknown client is a 400, a server without an app address answers 409 for mobile and serves web as before |
| Existing deployments | `The_single_setting_alone_still_works_and_is_the_only_entry`, `A_valid_list_of_two_urls_starts_the_server`, `Blank_settings_give_ten_requests_per_minute_which_is_what_docker_compose_passes_by_default` | the single key alone, a list of two, and empty compose variables all start and behave |

No test was run against a build with the limiter removed. The refusals are asserted as positive results (a
429 that was not otherwise produced), so they cannot pass without it.

## Limits

- **One address is not one person.** A room behind one NAT, or Docker showing every client as one gateway
  address, shares a budget of 10 per minute per endpoint. Successful requests count as much as failed ones.
  Both numbers are configuration.
- **Per address, not per account.** Someone with many addresses guesses at the limit of each. There is no lock
  on an account, no delay that grows, no CAPTCHA.
- **In memory, per process.** A restart resets every counter, and two server instances would each count for
  themselves. `docker-compose.yml` runs one.
- **The forwarded header is trusted, not verified.** With the knob on, the server does not check that the
  request came from the proxy. If the API's port is reachable directly, the last entry is whatever the client
  wrote and the limit can be bypassed. Exactly one proxy is assumed: with two in a row the last entry is the
  inner proxy's address, so all clients share one budget. There is no list of known proxies and no hop count.
- **Only six routes.** `/auth/oidc/providers`, `/me`, the connection routes (`/connections/...`) and
  everything behind a token are not limited. `/about.json` and `/health` are untouched on purpose.
- **The list does not choose.** The callback always returns to the first allowed entry. The other entries are
  accepted and checked but nothing selects them: a request names a client (`web` or `mobile`), never an address,
  so the web list stays a set of checked pages with one target, and the app has one address of its own.
- **One app address, not a list.** There is one `Area:Mobile:LoginCallbackUrl`, and a stack serving two flavors
  of the app (debug and release schemes, say) picks one. It is a check at start, not a registry of devices.
- **The check runs only when it can matter.** It runs when a database is configured (login providers are not
  registered otherwise) and at least one login provider is on. With no provider, a malformed `PUBLIC_WEB_URL`
  does not stop the start.
- **Stricter than before, on purpose.** A web client reached over plain `http` by a network address
  (`http://192.168.1.20:8081`) was accepted and is now refused at start, with the value in the message. Serve
  it over https or reach it as `localhost`.
- **The OpenAPI contract does not mention the 429.** `src/server/openapi/area.json` is not regenerated on this
  branch, so a client generated from it does not know the new response.
- **Shared test host.** The tests of the other classes run on a host with a limit of 100000, because they
  register and log in dozens of times from one address; `AuthRateLimitTests` sets its own. The window test
  waits for real time (about 2.5 seconds).
- **Not covered here.** How the phone opens the provider page, what it does with the one-time code it is sent
  back, and its token storage belong to the mobile ticket. This note measures the server half only: the address
  it hands out, and where it sends each client.
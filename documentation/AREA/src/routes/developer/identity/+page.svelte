<svelte:head>
  <title>Identity linking and delegated credentials - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="identity-and-delegated-credentials">Identity linking and delegated credentials</h1>
<p>
Two questions this page answers: how an identity that lives at a third party (a Google account) becomes a
local AREA user, and what happens, from consent to deletion, to the OAuth2 tokens AREA holds on behalf of a
user. It describes the code as it is on the <code>dev</code> branch, including what the code does not do. Every
claim names the file and the member it comes from; a sentence that could not be settled by reading code is
listed in <a href="#9-not-established">Not established</a> instead of being asserted.
</p>
<p>
Encryption of the stored tokens is not repeated here: see
<a href="/developer/security">Token security and OAuth2</a> and the note
<a href="https://github.com/Yoyott29/Area/blob/dev/documentation/security/token-encryption.md">token-encryption.md</a>.
The tables are described in the <a href="/developer/database">database model</a>.
</p>

<h2 id="1-three-credentials-not-one">1. Three credentials, not one</h2>
<p>
The word "token" covers three different things in this code base. The rest of the page keeps them apart.
</p>
<table>
<thead>
<tr>
<th>What</th>
<th>Who it belongs to</th>
<th>Where it lives</th>
<th>Written by</th>
</tr>
</thead>
<tbody>
<tr>
<td>AREA access token (a JWT, HS256, claims <code>sub</code> and <code>email</code>)</td>
<td>The browser or phone that signed in</td>
<td>Not stored by the server. Lifetime <code>Jwt:LifetimeMinutes</code>, 1440 by default, and no refresh token.</td>
<td><code>TokenService.Issue</code> (<code>Area.Api/Auth/TokenService.cs</code>)</td>
</tr>
<tr>
<td>External identity: a provider id and a <code>sub</code></td>
<td>The person, at the provider</td>
<td><code>user_identities</code></td>
<td><code>LoginFlow.SignInAsync</code> (<code>Area.Infrastructure/OAuth/LoginFlow.cs</code>)</td>
</tr>
<tr>
<td>Delegated credential: the provider's access and refresh tokens</td>
<td>AREA, acting for the user</td>
<td><code>user_services</code>, encrypted</td>
<td><code>OAuthFlow.SaveAsync</code> with <code>TokenProtector.SetTokens</code>; rewritten by <code>ConnectionTokens.RefreshAsync</code></td>
</tr>
</tbody>
</table>
<p>
The two OAuth2 flows use the same machinery (<code>OAuthProvider</code>, <code>OAuthTokenClient</code>, the
<code>oauth_states</code> table) but answer different questions. Signing in answers <em>who is this</em> and
stores no provider token. Connecting a service answers <em>what may AREA do for this user</em> and stores the
tokens.
</p>

<h2 id="2-from-an-external-identity-to-a-local-user">2. From an external identity to a local user</h2>

<h3 id="21-configuration">2.1 Configuration</h3>
<p>
<code>LoginProviders.FromConfiguration</code> reads the section <code>Area:Login</code>, one child per provider
(<code>Area:Login:google:ClientId</code>, <code>ClientSecret</code>, <code>RedirectUri</code>, and optionally the
endpoints and <code>Scopes</code>). A provider is on once its <code>ClientId</code> is set; with one or two of the
three credential keys filled the server stops at startup (<code>OAuthProviders.Parse</code>). A login provider
must also have a userinfo endpoint, and as soon as one is on, <code>Area:Web:LoginCallbackUrl</code> must be set:
it is the page of the web client the browser returns to. Both rules throw <code>InvalidOperationException</code>
at startup rather than failing at the first sign-in.
</p>
<p>
Only one provider has built-in defaults for login: <code>OAuthProviderDefaults.ForLogin</code> knows
<code>google</code> (its authorization, token and userinfo endpoints, the scopes <code>openid email profile</code>
and the parameter <code>prompt=select_account</code>) and returns nothing for any other id, so another provider
needs every endpoint written in configuration. In <code>docker-compose.yml</code> the Google login reuses
<code>GOOGLE_OAUTH_CLIENT_ID</code> and <code>GOOGLE_OAUTH_CLIENT_SECRET</code>, with its own redirect address,
<code>PUBLIC_API_URL</code> followed by <code>/auth/oidc/callback</code>.
</p>

<h3 id="22-the-sequence">2.2 The sequence, from the button to the session</h3>
<ol>
<li>
<strong>Which buttons.</strong> The login page calls <code>GET /auth/oidc/providers</code>
(<code>OidcEndpoints.Providers</code>), which lists <code>LoginProviders.Ids</code>. An empty list means no button.
</li>
<li>
<strong>Start.</strong> The web client calls <code>GET /auth/oidc/&lt;providerId&gt;/start</code>
(<code>OidcEndpoints.Start</code>, then <code>LoginFlow.StartAsync</code>). An unknown provider id answers 404 with
the code <code>login_provider_unknown</code>. Otherwise one row is written to <code>oauth_states</code> (see the
table below), expired rows of any user are swept in the same call, and the answer is the provider URL and its
expiry. The browser is not redirected by the API: the client opens the URL itself.
</li>
<li>
<strong>Consent at the provider.</strong> The URL is built by <code>OAuthFlow.AuthorizationUrl</code>:
<code>response_type=code</code>, <code>client_id</code>, <code>redirect_uri</code>, <code>scope</code>,
<code>state</code>, <code>code_challenge</code> and <code>code_challenge_method=S256</code>, then the
provider's extra parameters.
</li>
<li>
<strong>Callback.</strong> The provider sends the browser to <code>GET /auth/oidc/callback</code>
(<code>OidcEndpoints.Callback</code>, then <code>LoginFlow.CompleteAsync</code>). The state row is read, then
deleted; only the request whose delete removed exactly one row goes on, so a state works once even when two
callbacks race, and it is spent even if what follows fails. The row must not be expired, the provider must not
have sent <code>error</code>, and the row must be a login row: <code>user_id</code> null and
<code>service_id</code> starting with <code>login:</code>. Then <code>OAuthTokenClient.ExchangeCodeAsync</code>
trades the code and the verifier at the token endpoint, and <code>GetIdentityAsync</code> reads
<code>sub</code>, <code>email</code> and <code>email_verified</code> from the userinfo endpoint with the new
access token. The provider's tokens are dropped after that: nothing writes them.
</li>
<li>
<strong>Find or create the user.</strong> <code>LoginFlow.SignInAsync</code>, detailed in section 2.4.
</li>
<li>
<strong>Back to the web client.</strong> The callback always answers with a redirect to
<code>Area:Web:LoginCallbackUrl</code>, with the result in the fragment, which browsers do not send to
servers. On success the fragment carries <code>code</code> (a one-time hand-off code) and <code>state</code>.
On failure it carries <code>error</code>, one of our own codes (<code>no_email</code>,
<code>account_exists</code>, <code>invalid_callback</code>, <code>invalid_grant</code>, <code>access_denied</code>,
<code>provider_unavailable</code>, <code>provider_rejected</code>); the provider's own error text never reaches
the browser.
</li>
<li>
<strong>Session.</strong> The web client sends <code>POST /auth/oidc/token</code> with that code and state
(<code>OidcEndpoints.Token</code>). <code>LoginHandoffs.TryTake</code> spends the code, checks the state in
constant time, and <code>TokenService.Issue</code> signs the AREA JWT for the user. Any failure is a bare 401.
</li>
</ol>

<h3 id="23-what-is-generated-and-where-it-lives">2.3 What is generated, and where it lives</h3>
<table>
<thead>
<tr>
<th>Value</th>
<th>How</th>
<th>Where it lives</th>
<th>For how long</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>state</code></td>
<td><code>OAuthFlow.RandomToken</code>: 32 bytes from <code>RandomNumberGenerator</code>, base64url (43 characters)</td>
<td><code>oauth_states.state</code>, the primary key</td>
<td><code>LoginFlow.StateLifetime</code>, 10 minutes, and single use</td>
</tr>
<tr>
<td>PKCE <code>code_verifier</code></td>
<td>The same function, a second draw</td>
<td><code>oauth_states.code_verifier</code>, in clear</td>
<td>As the state</td>
</tr>
<tr>
<td>PKCE <code>code_challenge</code></td>
<td>base64url of SHA-256 of the verifier (S256)</td>
<td>Only in the URL sent to the provider; recomputed, not stored</td>
<td>One request</td>
</tr>
<tr>
<td>Hand-off code</td>
<td><code>LoginHandoffs.Issue</code>: 32 random bytes, base64url</td>
<td>A <code>ConcurrentDictionary</code> in the memory of the API process, with the user id and the state</td>
<td><code>LoginHandoffs.Lifetime</code>, 1 minute, and single use</td>
</tr>
<tr>
<td><strong>nonce</strong></td>
<td><strong>Not generated.</strong> The flow does not ask for or read an ID token: it reads the userinfo endpoint instead (<code>OAuthTokenClient.GetIdentityAsync</code>), and <code>TokensAsync</code> keeps only <code>access_token</code>, <code>refresh_token</code>, <code>expires_in</code> and <code>scope</code>.</td>
<td>-</td>
<td>-</td>
</tr>
</tbody>
</table>
<p>
Replay of the authorization response is stopped by the single-use state and by PKCE, not by a nonce: with no ID
token in play, there is nothing a nonce would bind. The state row is shared with the connection flow, and the
two never accept each other's rows: login rows have <code>user_id</code> null and a <code>service_id</code>
prefixed <code>login:</code> (<code>LoginFlow.StatePrefix</code>); a connection row has a user.
</p>

<h3 id="24-how-the-identity-is-matched">2.4 How the identity is matched to a local user</h3>
<p><code>LoginFlow.SignInAsync</code>, in order:</p>
<table>
<thead>
<tr>
<th>Situation</th>
<th>What the code does</th>
</tr>
</thead>
<tbody>
<tr>
<td>A <code>user_identities</code> row exists for this provider and <code>sub</code></td>
<td>Signs in that row's user. The email the provider sends now is not looked at, and <code>users.email</code> is not updated.</td>
</tr>
<tr>
<td>No such row, and the provider gave no usable email (empty, over 254 characters, no <code>@</code>)</td>
<td>Refuses with <code>no_email</code>. Nothing is written.</td>
</tr>
<tr>
<td>No such row, a local user has the same email (lower-cased, trimmed), and the provider did not say <code>email_verified</code></td>
<td>Refuses with <code>account_exists</code>: the message tells the user to sign in with the password. Nothing is written. A missing <code>email_verified</code> counts as not verified.</td>
</tr>
<tr>
<td>No such row, a local user has the same email, and the provider says it is verified</td>
<td>Adds a <code>user_identities</code> row pointing at that existing user, and signs them in. The user's <code>password_hash</code> and <code>email_confirmed_at</code> are left as they were.</td>
</tr>
<tr>
<td>No such row and no local user with that email</td>
<td>Creates a <code>users</code> row with a new id, the email, <code>password_hash</code> null, and <code>email_confirmed_at</code> set to now only if the provider says the email is verified; then the <code>user_identities</code> row.</td>
</tr>
</tbody>
</table>
<p>
When two first sign-ins race, one of the inserts hits a unique index (<code>users_email_key</code> or
<code>user_identities_provider_subject_key</code>); the loser clears its tracked entities and goes around once
more, finds the winner's rows and signs that user in. A second unique violation is not caught.
</p>

<h3 id="25-tables-and-columns">2.5 The tables and columns that hold the link</h3>
<p>Read from <code>AreaDb.OnModelCreating</code>, the entities in <code>Area.Infrastructure/Entities</code> and the migration <code>20261206145559_InitialCreate</code>. Column names are the snake_case of the property names.</p>
<table>
<thead>
<tr>
<th>Table</th>
<th>Columns that matter here</th>
<th>Constraints</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>users</code></td>
<td><code>id</code>, <code>email</code>, <code>password_hash</code> (nullable), <code>email_confirmed_at</code> (nullable), <code>locale</code>, <code>created_at</code></td>
<td>Unique index <code>users_email_key</code> on <code>email</code></td>
</tr>
<tr>
<td><code>user_identities</code></td>
<td><code>id</code>, <code>user_id</code>, <code>provider</code>, <code>subject</code></td>
<td>Unique <code>user_identities_provider_subject_key</code> on (<code>provider</code>, <code>subject</code>); foreign key <code>user_id</code> to <code>users</code>, on delete cascade</td>
</tr>
<tr>
<td><code>oauth_states</code></td>
<td><code>state</code> (primary key), <code>user_id</code> (nullable), <code>service_id</code>, <code>code_verifier</code>, <code>redirect_uri</code>, <code>expires_at</code></td>
<td>Foreign key <code>user_id</code> to <code>users</code>, on delete cascade. For a login, <code>user_id</code> is null and <code>service_id</code> is <code>login:&lt;provider&gt;</code>.</td>
</tr>
</tbody>
</table>
<p>
The link is the pair (<code>provider</code>, <code>subject</code>), not the email. The email is only used once,
to decide whether a first-time identity joins an existing account.
</p>

<h3 id="26-rough-edges">2.6 Rough edges, as the code stands</h3>
<ul>
<li>
<strong>A password account can exist before the first external sign-in, and nobody has proved its email.</strong>
<code>AuthEndpoints.Register</code> creates the user with a password and never sets
<code>email_confirmed_at</code>; the tables <code>email_confirmations</code> (<code>EmailConfirmation</code>)
exist, but no endpoint creates or reads a row of it, and <code>email_confirmed_at</code> is written only when
<code>LoginFlow</code> creates an account. So anyone can register somebody else's address with a password they
choose. If that person later signs in with Google, which says the address is verified, the fourth row of the
table above applies: the identity is attached to the account whose password the first person set, and that
password keeps working. The case the code refuses is the opposite one (an unverified provider email meeting an
existing account). Closing this needs a confirmed-email check on the existing account before linking, which is a
code change and not part of this page.
</li>
<li>
<strong>The same person can sign in two ways, and a Google-created account cannot get a password.</strong> A
password account with a verified Google identity signs in either way and is one user. An account created by
Google has <code>password_hash</code> null: <code>AuthEndpoints.Login</code> answers 401 for it, and
<code>Register</code> with its email answers 409, so there is no route to add a password afterwards.
</li>
<li>
<strong>An identity link is permanent.</strong> No endpoint removes a <code>user_identities</code> row, and
only the single login provider <code>google</code> has defaults, so one user has at most one identity per
provider in practice.
</li>
<li>
<strong>The email at the provider can change without AREA noticing.</strong> Once linked, the match is by
<code>sub</code>; <code>users.email</code> keeps the value from the first sign-in.
</li>
<li>
<strong>The hand-off code is held in process memory.</strong> <code>LoginHandoffs</code> is a singleton with an
in-memory dictionary. With one API process that is fine, and a restart only drops sign-ins that are mid-way (its
own comment says so); with several instances behind a load balancer, <code>POST /auth/oidc/token</code> would
have to reach the instance that issued the code.
</li>
<li>
<strong>Abandoned states are swept lazily.</strong> Expired <code>oauth_states</code> rows are deleted only when
somebody starts a flow (<code>LoginFlow.StartAsync</code> and <code>OAuthFlow.StartAsync</code>), not on a timer.
</li>
</ul>

<h2 id="3-the-lifecycle-of-a-delegated-credential">3. The lifecycle of a delegated credential</h2>
<p>
Sequence: consent and exchange, storage, use, refresh, then revocation and deletion. Sections 3.1 to 3.4 are
what the code does; section 3.5 is mostly what it does not do.
</p>

<h3 id="31-consent-and-exchange">3.1 Consent and exchange</h3>
<p>
Providers are configuration, not code. <code>OAuthProviders.FromConfiguration</code> reads
<code>Area:OAuth:&lt;provider&gt;</code>: <code>ClientId</code>, <code>ClientSecret</code> and
<code>RedirectUri</code> (all three or none), and optionally <code>ServiceId</code>,
<code>AuthorizationEndpoint</code>, <code>TokenEndpoint</code>, <code>UserInfoEndpoint</code>, <code>Scopes</code>
(space or comma separated) and <code>AuthParameters:&lt;name&gt;</code>. An endpoint must be an absolute
http(s) URL. Missing endpoints and scopes come from <code>OAuthProviderDefaults.For</code>, which knows two
providers; at most one provider may serve a given service id.
</p>
<table>
<thead>
<tr>
<th>Provider (service)</th>
<th>Scopes asked by default</th>
<th>Extra authorization parameters</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>google</code> (service <code>gmail</code>)</td>
<td><code>openid</code>, <code>email</code>, <code>https://www.googleapis.com/auth/gmail.readonly</code>, <code>https://www.googleapis.com/auth/gmail.send</code></td>
<td><code>access_type=offline</code>, <code>prompt=consent</code>: Google returns a refresh token on every consent</td>
</tr>
<tr>
<td><code>github</code> (service <code>github</code>)</td>
<td><code>public_repo</code></td>
<td>none</td>
</tr>
</tbody>
</table>
<p>
The flow is <code>OAuthFlow</code>. <code>GET /connections/&lt;serviceId&gt;/start</code>
(<code>ConnectionEndpoints.Start</code>, authenticated) writes an <code>oauth_states</code> row with the user's id
and the service id, with the same 10-minute lifetime, and answers 200 with the URL: a navigation cannot carry the
bearer header, so the client opens the URL. An unknown service answers 404 <code>service_not_connectable</code>.
The provider then calls <code>GET /connections/callback</code> (<code>ConnectionEndpoints.Callback</code>, no
bearer token: the state row says which user this is). Unlike the login callback, it does not redirect: it
answers 200 with a <code>ConnectionResponse</code> (service, account, scopes, expiry, status; never a token) or a
problem document (400, 403, 502, 503 by failure kind). The state is deleted before the code is exchanged, so a
failed exchange means starting again.
</p>
<p>
After the exchange, <code>OAuthTokenClient.GetAccountAsync</code> reads the userinfo endpoint for the label the
interface shows, trying <code>login</code>, <code>email</code>, <code>preferred_username</code>, then
<code>sub</code>. A provider without a userinfo endpoint gets the label <code>default</code>
(<code>OAuthFlow.DefaultAccount</code>).
</p>

<h3 id="32-storage">3.2 Storage</h3>
<p>
<code>OAuthFlow.SaveAsync</code> upserts one <code>user_services</code> row per (<code>user_id</code>,
<code>service_id</code>, <code>external_account</code>), the unique index
<code>user_services_user_id_service_id_external_account_key</code>. It fills:
</p>
<table>
<thead>
<tr>
<th>Column</th>
<th>Content</th>
</tr>
</thead>
<tbody>
<tr><td><code>access_token_enc</code>, <code>refresh_token_enc</code> (nullable), <code>key_version</code></td><td>The tokens, encrypted by <code>TokenProtector.SetTokens</code>, the only writer</td></tr>
<tr><td><code>expires_at</code> (nullable)</td><td>Now plus <code>expires_in</code>, or null when the provider gives none</td></tr>
<tr><td><code>scopes</code></td><td>What the token endpoint reports, else the configured scopes</td></tr>
<tr><td><code>status</code></td><td><code>active</code> or <code>needs_reconnect</code> (a check constraint); set to <code>active</code> on every connection</td></tr>
<tr><td><code>external_account</code></td><td>The label above</td></tr>
</tbody>
</table>
<p>
Connecting the same account again updates the row in place. If the provider does not repeat a refresh token,
the old one is kept (<code>OAuthFlow.OldRefreshToken</code>). Several accounts of one service are possible
(different <code>external_account</code>), and the nodes use the oldest one
(<code>ConnectionTokens.LoadAsync</code>, <code>ConnectionStatuses.ListAsync</code>).
</p>
<p>
How the tokens are protected (AES-256-GCM, a key outside the database, key versions, what is deliberately left in
clear) is in <a href="/developer/security">Token security and OAuth2</a> and in
<a href="https://github.com/Yoyott29/Area/blob/dev/documentation/security/token-encryption.md">token-encryption.md</a>;
this page does not restate it.
</p>

<h3 id="33-use">3.3 Use</h3>
<p>
A connector never sees the table. It receives an <code>IConnectionAccessor</code> and calls
<code>GetAccessTokenAsync</code>. The engine's implementation is <code>StoredConnection</code>
(<code>Area.Engine/Runs</code>), which opens its own scope for each call, so a refresh is committed on its own
and not inside the transaction that holds the run, and asks
<code>ConnectionTokens.GetValidAccessTokenAsync(userId, serviceId)</code>. That method:
</p>
<ol>
<li>loads the user's oldest row for the service; none means <code>ConnectionMissingException</code>;</li>
<li>refuses a row whose <code>status</code> is not <code>active</code> (<code>ReconnectRequiredException</code>);</li>
<li>returns the decrypted access token when <code>expires_at</code> is null or more than <code>RefreshMargin</code> (60 seconds) away;</li>
<li>otherwise refreshes (section 3.4).</li>
</ol>
<p>
<code>StoredConnection</code> turns the outcomes into node errors: no account is the permanent
<code>not_connected</code>, a row to reconnect is the permanent <code>reconnect_required</code>, a transient
provider failure is a transient error (the run retries), any other OAuth failure is the permanent
<code>connection_refused</code>. The GitHub connector falls back to the deployment token only for
<code>not_connected</code> (<code>GitHubCredential.ResolveAsync</code>); a grant that exists but cannot be used
stops the step instead of running under another identity.
</p>

<h3 id="34-refresh">3.4 Refresh</h3>
<p><code>ConnectionTokens.RefreshAsync</code>:</p>
<ul>
<li>
With a refresh token, <code>OAuthTokenClient.RefreshAsync</code> asks the token endpoint. On success the new
access token, the refresh token (the old one if none is returned), <code>expires_at</code> and <code>scopes</code>
are written with a compare-and-swap on the access-token blob we read; a caller that loses the swap discards its
result and returns the winner's token.
</li>
<li>
If the provider answers <code>invalid_grant</code> (also GitHub's <code>bad_refresh_token</code>), or
<strong>if there is no refresh token at all</strong>, <code>NeedsReconnectAsync</code> sets
<code>status</code> to <code>needs_reconnect</code> (once, by the same swap), logs a warning and throws
<code>ReconnectRequiredException</code>. <strong>The code has no other answer: the user must sign in to that
service again.</strong> <code>GET /connections</code> then reports <code>needs_reconnect</code> with credential
<code>none</code>, and the nodes of that service stop until the user connects again.
</li>
<li>
A transient failure (network, 5xx, 429) leaves the row untouched; the run retries later. Any other rejection
becomes the permanent <code>connection_refused</code> and also leaves the row as it was.
</li>
</ul>
<p>
What this means for a provider that issues no refresh token. No provider configured here is in that case
(Google asks for one with <code>access_type=offline</code>, and the GitHub answer depends on a setting at
GitHub, see section 9), but it is the case <code>NeedsReconnectAsync</code> exists for, and the one a new
connector with a permanent access token lands in:
</p>
<ul>
<li>If its token response has an <code>expires_in</code>, the row gets an <code>expires_at</code>, and the first use after expiry flips the row to <code>needs_reconnect</code>: the user must consent again.</li>
<li>If its token response has no <code>expires_in</code>, <code>expires_at</code> stays null, <code>GetValidAccessTokenAsync</code> never refreshes and returns the stored token for as long as it is stored. The row stays <code>active</code> even after the provider stops accepting the token (next point).</li>
</ul>
<p>
<strong>A refusal at the provider before expiry does not change the row.</strong> Nothing outside
<code>NeedsReconnectAsync</code> writes <code>needs_reconnect</code>. When GitHub or Gmail answers 401 to a token
that was valid by our clock, the connector raises a permanent error for that step
(<code>GitHubCredential.Unauthorized</code>, <code>github_unauthorized</code>; <code>GmailHttp</code>,
<code>gmail_unauthorized</code>), whose message tells the user to reconnect, but the row stays
<code>active</code> and <code>GET /connections</code> keeps saying <code>connected</code>. Every later run fails
the same way until the user connects again, which overwrites the row.
</p>

<h3 id="35-revocation-and-deletion">3.5 Revocation and deletion</h3>
<table>
<thead>
<tr>
<th>Event</th>
<th>What the code does</th>
<th>Consequence</th>
</tr>
</thead>
<tbody>
<tr>
<td>The user disconnects a service in AREA</td>
<td><code>DELETE /connections/&lt;serviceId&gt;</code> (<code>ConnectionEndpoints.Disconnect</code>): <code>ConnectionRemovals.DisconnectAsync</code> revokes the grant at the provider when it publishes a revocation endpoint, then deletes the rows of that user and service. 204 on the way out, 404 with <code>service_not_connected</code> when no account is stored, which is also the answer of a second delete.</td>
<td>The connection disappears from <code>GET /connections</code> as <code>not_connected</code>: its nodes fall back to the deployment's credential (GitHub) or stop with <code>not_connected</code> (Gmail, Notion). A run in flight keeps the token it had read, and a refresh racing the delete writes nothing. The button that calls this belongs to the clients (the Services pages).
</tr>
<tr>
<td>AREA tells the provider the grant is revoked</td>
<td>On a disconnect and on an account delete, and only where the provider publishes one: <code>OAuthProvider.RevocationEndpoint</code> (Google's documented URL is known, a GitHub OAuth App publishes none) and <code>OAuthTokenClient.RevokeAccessTokenAsync</code>, which posts the access token the RFC 7009 way. Best effort: a provider that does not answer is logged and the row goes anyway.</td>
<td>A revoked grant stops working at the provider as well as here. Where there is no endpoint, tokens stay valid there until they expire or the user revokes AREA, whatever happens in AREA.</td>
</tr>
<tr>
<td>The user revokes AREA at the provider</td>
<td>Detected late, and only some of the time: at the next refresh (<code>invalid_grant</code> becomes <code>needs_reconnect</code>), or per run when a connector gets a 401 (a failed step, no change to the row; section 3.4).</td>
<td>Runs fail with <code>reconnect_required</code> or <code>github_unauthorized</code> and similar; the encrypted tokens remain in the database.</td>
</tr>
<tr>
<td>The user deletes their AREA account</td>
<td><code>DELETE /me</code> (<code>AuthEndpoints.DeleteMe</code>): the grants are revoked first, then <code>db.Users.Remove</code> and the cascade of <code>users</code> takes <code>user_identities</code>, <code>user_services</code>, <code>oauth_states</code>, <code>areas</code> with their <code>runs</code>, <code>run_steps</code> and <code>seen_events</code>, <code>refresh_tokens</code> and <code>email_confirmations</code>. 204, and 401 when the account is already gone.</td>
<td>A person's data leaves through the product, encrypted tokens included. Every foreign key reaches <code>users</code>, directly or through <code>areas</code>, so nothing is left behind, and the grants are named before the tokens disappear. <code>GET /me</code> answers 401 for a deleted user, but a JWT already issued stays valid until its <code>exp</code> on any route that does not read the user.</td>
</tr>
<tr>
<td>A user deletes one AREA (workflow)</td>
<td><code>AreaEndpoints.Delete</code> removes the workflow and, by cascade, its runs.</td>
<td>The connection in <code>user_services</code> is not touched.</td>
</tr>
</tbody>
</table>

<h2 id="4-state-of-a-connection">4. States of a connection</h2>
<table>
<thead>
<tr>
<th>From</th>
<th>To</th>
<th>Caused by</th>
</tr>
</thead>
<tbody>
<tr><td>(no row)</td><td><code>active</code></td><td>The callback of <code>OAuthFlow.CompleteAsync</code> (<code>SaveAsync</code>)</td></tr>
<tr><td><code>active</code></td><td><code>active</code>, new tokens</td><td>A refresh (<code>ConnectionTokens.RefreshAsync</code>) or a new consent</td></tr>
<tr><td><code>active</code></td><td><code>needs_reconnect</code></td><td><code>ConnectionTokens.NeedsReconnectAsync</code>: <code>invalid_grant</code> at a refresh, or no refresh token when one is due</td></tr>
<tr><td><code>needs_reconnect</code></td><td><code>active</code></td><td>Only a new consent, which writes the row again (<code>SaveAsync</code> sets <code>Status</code> to <code>active</code>)</td></tr>
<tr><td>any</td><td>(no row)</td><td><code>DELETE /connections/&lt;serviceId&gt;</code> (<code>ConnectionRemovals.DisconnectAsync</code>), the cascade of a deleted <code>users</code> row (<code>DELETE /me</code>), or a manual delete in the database</td></tr>
</tbody>
</table>

<h2 id="5-who-can-read-a-stored-token">5. Who can read a stored token</h2>
<ul>
<li>
<strong>The API process.</strong> It holds the key (<code>TOKEN_ENCRYPTION_KEY</code> or
<code>Area:TokenEncryption:Key</code>) and is the only code that decrypts, through
<code>TokenProtector.ReadAccessToken</code> (called by <code>ConnectionTokens</code>) and
<code>ReadRefreshToken</code> (called by <code>ConnectionTokens</code> and, to keep an old refresh token on a
reconnect, by <code>OAuthFlow</code>). A connector receives one access token for one call, not the table.
</li>
<li>
<strong>An attacker with the database only</strong> (a dump, a stolen backup, a read-only SQL injection) gets
ciphertext: no access or refresh token. They do get which accounts each user linked, the scopes, the expiry, the
status, the provider subjects in <code>user_identities</code>, the password hashes, and the
<code>code_verifier</code> of any sign-in or connection still in flight. A verifier alone is not enough to use
a code: the exchange also needs the client secret.
</li>
<li>
<strong>An attacker with the database and the key</strong> (or the process environment) gets every token. A stolen token then works at the provider until it expires or the user revokes AREA there; a disconnect
revokes it where the provider publishes a revocation endpoint and nowhere else (section 3.5), so deleting
the row alone does not make a copied token useless.
</li>
<li>
<strong>An attacker who can write to the database</strong> cannot read tokens, but ciphertext is not bound to
its row: the GCM associated data is the version byte only (<code>TokenProtector.Encrypt</code>), so a blob copied
from one user's row into another's decrypts normally.
</li>
</ul>
<p>
The measurements behind these statements (a raw <code>bytea</code> containing neither token, every flipped byte
refused, no token in the logs of a reaction) are in the security note and its evidence file; they are not
repeated here, and the connection and login callbacks have no log test (see
<a href="/developer/security">Token security and OAuth2</a>).
</p>

<h2 id="6-what-the-code-does-not-do">6. What the code does not do, in one list</h2>
<ul>
<li>No revocation where the provider publishes no revocation endpoint: a disconnected GitHub grant stays valid there until it expires.</li>
<li>No unlinking of an external identity, and no way to add a password to an account created by Google.</li>
<li>No email confirmation: the table exists, nothing uses it, so a password account's email is never proved.</li>
<li>No nonce and no ID token validation in the login flow; the identity comes from the userinfo endpoint.</li>
<li>No change of <code>status</code> when a provider refuses a token that has not expired by our clock.</li>
<li>No refresh for a token whose <code>expires_in</code> was never given.</li>
</ul>

<h2 id="7-where-to-look">7. Where to look</h2>
<table>
<thead>
<tr>
<th>Question</th>
<th>File and member</th>
</tr>
</thead>
<tbody>
<tr><td>Login routes</td><td><code>Area.Api/Endpoints/OidcEndpoints.cs</code>: <code>Providers</code>, <code>Start</code>, <code>Callback</code>, <code>Token</code></td></tr>
<tr><td>Password routes</td><td><code>Area.Api/Endpoints/AuthEndpoints.cs</code>: <code>Register</code>, <code>Login</code>, <code>Me</code></td></tr>
<tr><td>Login providers, matching rules</td><td><code>Area.Infrastructure/OAuth/LoginFlow.cs</code>: <code>LoginProviders</code>, <code>LoginFlow.StartAsync</code>, <code>CompleteAsync</code>, <code>SignInAsync</code></td></tr>
<tr><td>Hand-off code</td><td><code>Area.Api/Auth/LoginHandoffs.cs</code></td></tr>
<tr><td>Connection providers and defaults</td><td><code>OAuth/OAuthProvider.cs</code>: <code>OAuthProviders.FromConfiguration</code>; <code>OAuth/OAuthProviderDefaults.cs</code></td></tr>
<tr><td>Consent, exchange, save</td><td><code>OAuth/OAuthFlow.cs</code>; <code>OAuth/OAuthTokenClient.cs</code>; <code>Area.Api/Endpoints/ConnectionEndpoints.cs</code></td></tr>
<tr><td>Encryption</td><td><code>Area.Infrastructure/TokenProtector.cs</code></td></tr>
<tr><td>Use and refresh</td><td><code>OAuth/ConnectionTokens.cs</code>; <code>Area.Engine/Runs/StoredConnection.cs</code>; <code>OAuth/ConnectionStatuses.cs</code></td></tr>
<tr><td>Tables</td><td><code>Area.Infrastructure/AreaDb.cs</code>, <code>Entities/AccountEntities.cs</code>, <code>Entities/ServiceEntities.cs</code>, <code>Migrations/20261206145559_InitialCreate.cs</code></td></tr>
</tbody>
</table>
<p>(Paths under <code>src/server/src/</code>; <code>OAuth/</code> is <code>Area.Infrastructure/OAuth/</code>.)</p>

<h2 id="8-two-comments-in-the-code-that-no-longer-match">8. Two comments in the code that no longer match</h2>
<ul>
<li>The summary of <code>OAuthState.UserId</code> says it is null "when the user logs in and connects a service in one go". Today it is null for a login state only, and the login callback requires it to be null.</li>
<li>The component diagram of the <a href="/developer/architecture">architecture page</a> still labels sign-in with an identity provider "planned"; the login flow above is implemented.</li>
</ul>

<h2 id="9-not-established">9. Not established</h2>
<ul>
<li>
<strong>A provider that issues no refresh token.</strong> Notion is the service usually meant by that, and no
Notion provider, connector or configuration entry exists in this repository, so nothing above was read from a
Notion integration. Whether such a provider's token response carries <code>expires_in</code>, which decides
between the two outcomes in section 3.4, and whether Notion in particular issues a refresh token today, were
not established here.
</li>
<li>
<strong>GitHub token lifetime.</strong> What this code does with a GitHub token that has no <code>expires_in</code>
is established (it is never refreshed). Whether the OAuth App the team registered issues expiring tokens and
refresh tokens depends on a setting at GitHub and could not be read from the code.
</li>
<li>
<strong>Signing in with GitHub.</strong> The login flow requires a <code>sub</code> in the userinfo answer and
<code>OAuthProviderDefaults.ForLogin</code> has no GitHub entry. Whether a hand-written <code>Area:Login:github</code>
section would work, or stop at <code>no_subject</code>, was not tested.
</li>
<li>
<strong>Several API instances.</strong> Whether the deployment ever runs more than one instance, which would
break the in-memory hand-off of section 2.6, is not stated anywhere this page could read.
</li>
<li>
<strong>JWT validity after the account is gone.</strong> <code>GET /me</code> checks that the user still exists;
whether other routes do the same was not checked route by route.
</li>
<li>
<strong>Mobile client.</strong> The statements about what the client offers come from the web client's API
module. The architecture page says the mobile client does not offer connections; the mobile code was not read.
</li>
<li>
<strong>Unused tables.</strong> <code>refresh_tokens</code> and <code>email_confirmations</code> have no reader or
writer in <code>src/server/src</code> outside the migrations and the model. Whether another component is meant to
use them was not established.
</li>
</ul>
</article>

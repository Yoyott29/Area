<svelte:head>
  <title>Token security and OAuth2 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="token-security">Token security and OAuth2</h1>
<p>
Two questions this page answers: what a dump of the database actually reveals, and how a service gets
connected without depending on the internet. Last reviewed: 2026-12-14.
</p>
<h2 id="1-provider-tokens-are-encrypted-at-rest">
1. Provider tokens are encrypted at rest (SEC-CRYPTO)</h2>
<p>
The tokens a user links to AREA never reach the database in clear. The columns of
<code>user_services</code>:
</p>
<table>
<thead>
<tr>
<th>Column</th>
<th>Content</th>
<th>Stored as</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>access_token_enc</code></td>
<td>provider access token</td>
<td>AES-256-GCM blob</td>
</tr>
<tr>
<td><code>refresh_token_enc</code></td>
<td>provider refresh token (nullable)</td>
<td>AES-256-GCM blob</td>
</tr>
<tr>
<td><code>key_version</code></td>
<td>which key encrypted the blob</td>
<td>integer, equal to the blob's first byte</td>
</tr>
</tbody>
</table>
<p>Blob layout, written by <code>TokenProtector</code>:</p>
<pre class="language-text"><code>[key version: 1 byte][nonce: 12 bytes, random per encryption][ciphertext][GCM tag: 16 bytes]</code></pre>
<p>
The version byte is authenticated: it is part of the GCM associated data, so a blob cannot be decrypted
under one version and quietly rewritten under another. <code>TokenProtector.SetTokens</code> is the only
code that fills the two token columns and <code>key_version</code>, so the columns cannot disagree with
each other.
</p>
<h2 id="2-where-the-key-is">2. Where the key is</h2>
<ul>
<li>
<code>TOKEN_ENCRYPTION_KEY</code> in the environment, or <code>Area:TokenEncryption:Key</code> in
configuration: base64 of 32 bytes, generated with <code>openssl rand -base64 32</code>. It is in neither
the database nor Git, because <code>.env</code> is ignored.
</li>
<li>
With a database configured and the key missing, not base64, or not 32 bytes, the server refuses to start
and names the variable to set. There is no default key and no random one: a random key would make every
stored token unreadable at the next restart.
</li>
<li>Losing the key means every user reconnects their services. It is backed up apart from database dumps.</li>
</ul>
<h2 id="3-rotation">3. Rotation</h2>
<p>
<code>TokenProtector</code> accepts several keys by version: it always encrypts with the highest and
decrypts with the version named in the blob, so version 1 rows stay readable once version 2 exists. Today
the configuration provides one key (version 1); loading several keys from configuration is not wired yet.
</p>
<h2 id="4-what-is-not-encrypted-on-purpose">4. What is not encrypted, on purpose</h2>
<ul>
<li>
<code>external_account</code> (the GitHub login, the Gmail address): shown in the interface and part of a
unique index, so it has to stay readable.
</li>
<li>
<code>service_id</code>, <code>scopes</code>, <code>expires_at</code>, <code>status</code>: the engine
needs them to decide when to refresh a token or ask for a reconnect, without opening it.
</li>
</ul>
<p>
Our own login sessions are a different table (<code>refresh_tokens</code>) and are not provider
credentials. A database dump therefore reveals which accounts a user linked, and with which permissions,
but no credential that can call a provider.
</p>
<h2 id="5-what-a-corrupted-blob-does">5. What a corrupted blob does</h2>
<p>
An altered byte, a truncated blob, an unknown version or a blob written by another key raises
<code>CryptographicException</code>. Reading through <code>ReadAccessToken</code> or
<code>ReadRefreshToken</code> wraps it in an <code>InvalidOperationException</code> that names the service
and the user. A corrupted or empty token is never returned as if it were valid.
</p>
<h2 id="6-proof">6. Proof</h2>
<p>
<code>src/server/tests/Area.Api.Tests/TokenProtectorTests.cs</code> (unit) and
<code>TokenEncryptionDatabaseTests.cs</code> (integration, against real PostgreSQL 19) cover: the round
trip, two encryptions of one token producing different blobs, every single flipped byte refused, truncated
and foreign-key blobs refused, errors naming service and user, version 1 rows read after a rotation and
rewritten as version 2, a missing or malformed key stopping startup, and a raw <code>bytea</code> read with
plain SQL containing neither token. On a running stack a real row measured 72 bytes: one version byte, the
12-byte nonce, the ciphertext, the 16-byte tag.
</p>
<h2 id="7-the-oauth2-flow">7. The OAuth2 flow</h2>
<p>
Connecting a service is the authorization-code flow with PKCE. <code>code_challenge_method</code> is
S256: the challenge sent to the provider is <code>BASE64URL(SHA256(verifier))</code> (RFC 7636), and the
verifier is only ever sent back over TLS to the token endpoint. The <code>state</code> is not a form
field we trust: it keys a row of <code>oauth_states</code> that holds the user id and the verifier, so the
provider comes back to an unauthenticated callback and the server still knows who was connecting. The
provider then gets three endpoints from configuration: authorize, token, userinfo.
</p>
<p>
Nothing about a token, a code or a client secret is logged or echoed by the endpoints that handle them.
</p>
<h2 id="8-a-provider-inside-the-stack">8. A provider inside the stack: the demo IDP</h2>
<p>
<code>src/server/src/Area.DemoIdp</code> is a real OAuth2 provider that ships in
<code>docker-compose.yml</code> as the <code>idp</code> service, published on port 8090. It exists so the
whole flow can be shown, and tested, on one machine: no internet, no Google account, nothing to register.
</p>
<table>
<thead>
<tr>
<th>Endpoint</th>
<th>What it does</th>
</tr>
</thead>
<tbody>
<tr>
<td><code>GET /authorize</code></td>
<td>Shows the consent page: it lists the requested scopes and the single demo account it signs in as.</td>
</tr>
<tr>
<td><code>POST /authorize/consent</code></td>
<td>Issues the code. The values stored for that <code>state</code> win over whatever the form posts.</td>
</tr>
<tr>
<td><code>POST /token</code></td>
<td>Trades code, verifier and client credentials for an access token, and checks the S256 challenge.</td>
</tr>
<tr>
<td><code>GET /userinfo</code></td>
<td>Names the account the token belongs to.</td>
</tr>
<tr>
<td><code>GET /health</code></td>
<td>What the container health check reads.</td>
</tr>
</tbody>
</table>
<p>
The browser opens the address in <code>DEMO_IDP_PUBLIC_URL</code> (port <code>DEMO_IDP_PORT</code>), and
the server calls the provider as <code>http://idp:8090</code> over the compose network, which is why the
two addresses differ. <code>DEMO_IDP_CLIENT_ID</code> and <code>DEMO_IDP_CLIENT_SECRET</code> are demo
constants prefilled in <code>.env.example</code>: they are not secrets. The environment keys of this
provider are the <code>Area__OAuth__demo__*</code> variables of the server.
</p>
<p>
<b>The demo provider is a fallback.</b> It serves the service id <code>gmail</code> only while Google is
not configured. Filling the three <code>GOOGLE_OAUTH_*</code> variables hands <code>gmail</code> to
Google and the demo provider steps aside, with nothing to edit: a service id has exactly one provider, and
the rule that decides which one is in the code, not in <code>.env</code>.
</p>
<p>
Proof: <code>src/server/tests/Area.DemoIdp.Tests</code> (39 tests on the endpoints, the PKCE check, the
consent page and the error paths), <code>ConnectionStartTests.cs</code> for the fallback rule,
<code>DemoIdpFlowTests.cs</code> for the API driving a real provider, and the flow run end to end in a
browser against the compose stack.
</p>
</article>

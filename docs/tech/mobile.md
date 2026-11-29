# Technology selection: mobile client (Android)

Status: decided · Scope: Android client that lists, enables and disables automations and shows executions. It does not build workflows (web only). The server address must be configurable.

## Criteria

| # | Criterion | Why it matters here |
| --- | --- | --- |
| C1 | Accessibility (TalkBack) | WCAG AA is audited on mobile too |
| C2 | Security | Tokens and OAuth2/OIDC login on the phone |
| C3 | Code sharing / team fit | Four people, one mobile client, little time |
| C4 | Installable artifact | The stack must produce an installable Android app |

## Comparison (5 options)

| Option | C1 Accessibility | C2 Security | C3 Sharing and team fit | Verdict |
| --- | --- | --- | --- | --- |
| **Flutter (Dart)** | Semantics tree exposed to TalkBack; `Semantics` widget; tap-target and contrast guideline checks in the test framework | `flutter_secure_storage` (Android Keystore) for tokens; OAuth2 through the system browser (`flutter_appauth`) | One codebase, API client generated from OpenAPI, hot reload; Dart is new but close to C# | **Chosen** |
| Kotlin + Jetpack Compose | Best native TalkBack support | Keystore natively, no abstraction layer | Android only, Kotlin is new to the team | Fallback if the TalkBack test fails in Flutter |
| React Native | Good, uses native components; depends on third-party libraries | Keystore through libraries; large npm dependency surface | JavaScript close to the web stack; bridge and upgrades add maintenance | Not chosen: no clear gain over Flutter |
| Capacitor/Ionic (web app in a WebView) | Reuses web work, but TalkBack behaviour in a WebView varies by device | WebView attack surface (XSS can reach native APIs through plugins) | Maximum reuse of the Svelte client | Not chosen: harder to audit |
| PWA only | Same as web | No secure native storage | No extra code, but not an installable Android app in the sense of the brief | Not chosen |

## Evidence

- Not available yet. There is no mobile code in the repository, so this table comes from reading the documentation, not from measurements.
- Planned spike: a Flutter screen with a list and a toggle, checked with TalkBack on a real device, plus a release `.apk` built in Docker.

## Decision

**Flutter.** One codebase and a semantics tree we can test with TalkBack. Fallback: Kotlin + Compose.

## Consequences and risks

- Dart is a new language for the team.
- A Flutter build inside Docker Compose needs to be proven early (requirement: installable Android app from the stack).

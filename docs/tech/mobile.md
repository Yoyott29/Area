# Mobile (Android)

Scope: lists, enables and disables automations, shows executions. No workflow building (web only). Server address is configurable.

## Criteria

| # | Criterion | Why |
| --- | --- | --- |
| C1 | Accessibility (TalkBack) | WCAG AA is audited on mobile too |
| C2 | Security | Tokens and OAuth2 login on the phone |
| C3 | Team fit | One mobile developer, little time |
| C4 | Installable app | The stack must produce an `.apk` |

## Comparison

| Option | C1 Accessibility | C2 Security | C3 Team fit | Verdict |
| --- | --- | --- | --- | --- |
| **Flutter** | Semantics tree for TalkBack, a11y checks in tests | Keystore via `flutter_secure_storage`, OAuth2 via `flutter_appauth` | One codebase, Dart close to C# | **Chosen** |
| Kotlin + Compose | Best native TalkBack | Native Keystore | Kotlin new to the team | Fallback |
| React Native | Good, via libraries | Large npm surface | Close to web stack | No clear gain |
| Capacitor (WebView) | TalkBack varies by device | WebView attack surface | Reuses web code | Harder to audit |
| PWA | Same as web | No secure storage | No extra code | Not an installable app |

## Evidence

No mobile code yet. Planned spike: a list with a toggle checked with TalkBack on a real device, and an `.apk` built in Docker.

## Decision

**Flutter:** one codebase and a semantics tree testable with TalkBack. Fallback: Kotlin + Compose.

## Risks

Dart is new to the team. Building the `.apk` in Docker must be proven early.

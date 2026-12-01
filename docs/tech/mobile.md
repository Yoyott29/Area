# Mobile client (Android)

**Decision: Flutter (Dart).** Runner-up and fallback: Kotlin + Jetpack Compose. Last reviewed: 2026-12-01.

## 1. Scope: what the mobile app must do in AREA

The subject gives the mobile client a smaller role than the web client: it **consumes and monitors** workflows; building them is web only. The app must:

- let the user set the **server address** (subject: "Clients & Server");
- log in with a password or OpenID Connect, securely: PKCE, tokens in secure storage (SEC-AUTH);
- connect services through OAuth2 (the browser opens the provider page);
- list workflows, **enable / disable** them, and show **executions** (what ran, what failed);
- reach **WCAG 2.1 AA** (checked with TalkBack) and work in **French and English**;
- be produced as an installable **`.apk` by Docker Compose**;
- offer the same services as the web client: the subject counts features "based on the less complete client".

iOS is a bonus in the subject; we do not target it, but a cross-platform tool keeps the door open.

## 2. Criteria

C1 to C4 come from the first version of this document. C5 to C8 were added after review. C9 is kept low on purpose.

| # | Criterion | Weight | Why it matters for us |
| --- | --- | --- | --- |
| C1 | Accessibility (TalkBack) | 20 % | WCAG AA is audited on mobile too, with a report. |
| C2 | Security | 15 % | OAuth2/OIDC on a phone (PKCE, redirect handling) and token storage in the Android Keystore. |
| C3 | Learning curve for first-time mobile developers | 15 % | No one in the team has ever built a mobile app (section 9). |
| C4 | Installable app built in Docker | 10 % | Hard requirement: Compose must produce the `.apk`. |
| C5 | **Maintainability / handover** | 10 % | Typed language, one project structure, readable UI code, docs, hiring pool. |
| C6 | **Libraries for our tasks** | 10 % | OAuth2 PKCE, secure storage, HTTP client, OpenAPI client generation, i18n, navigation. |
| C7 | **Alive / recent updates** | 5 % | Android changes every year; the tool must follow. Low weight: all options are active. |
| C8 | **Team factor** | 10 % | What the team already knows (C#, Svelte, SQL) and does not know (mobile). |
| C9 | Performance | 5 % | Our screens are lists and toggles. Any option is fast enough. |

**How weights were chosen:** accessibility is graded and hard to fix late (20 %). Security and the learning curve get 15 % each because the mobile owner must deliver secure login (SEC-AUTH) in a new field. The `.apk` requirement is pass/fail, so 10 % is enough to separate "easy" from "possible".

## 3. Options considered

- **Flutter.** Google's UI toolkit. One Dart codebase, its own rendering engine, a widget tree for UI, hot reload. Builds Android (and iOS) apps. Accessibility goes through a semantics tree that Android exposes to TalkBack.
- **Kotlin + Jetpack Compose.** Android's official native stack. Best platform integration and the smallest app, but requires Kotlin, Gradle and the Android lifecycle.
- **React Native.** Native widgets driven by JavaScript/React. Large ecosystem, but it assumes React knowledge.
- **.NET MAUI.** Microsoft's cross-platform UI in C# and XAML. Uses the language the server owner knows.
- **Capacitor.** Wraps a web app in a native WebView. Could reuse web code, but our web client is Svelte, not designed for mobile screens, and WebView accessibility varies.

Eliminated early: **PWA** (no `.apk` without a wrapper, no Keystore-backed secure storage).

## 4. Comparison

Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.

| Option | C1 A11y (20) | C2 Security (15) | C3 Learning (15) | C4 APK in Docker (10) | C5 Handover (10) | C6 Libraries (10) | C7 Alive (5) | C8 Team (10) | C9 Perf (5) | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Flutter** | 4: Material widgets have semantics; custom widgets need `Semantics`; a11y checks in widget tests | **5**: `flutter_appauth` (PKCE), `flutter_secure_storage` (Keystore) | **5**: one language, one CLI, hot reload, simple widget model | 4: community Docker image; must be proven early | 4: typed Dart, `flutter analyze`, official architecture guide | 5: pub.dev packages for every task, 160/160 scores | 5: monthly releases | **4**: no mobile experience, but Dart is close to C#/Java | 4: fastest first frame in the cited test; bigger app | **4.45** |
| Kotlin + Compose | **5**: native TalkBack, Compose semantics | 5: AppAuth-Android, Keystore | 3: Kotlin + Gradle + Android lifecycle, all new | **5**: Gradle in Docker is standard | 4: official architecture guides; Gradle complexity | 5: official Android libraries | 5 | 2: Kotlin and Android new to all | **5**: smallest app, least memory | 4.30 |
| React Native | 4: accessibility props map to native views | 4: `react-native-app-auth`, Keychain/Keystore libraries; large npm surface | 3: needs React, which the team does not use | 4: Gradle in Docker, or Expo cloud builds | 3: JS churn, upgrades are known to be painful | 4: big but uneven | 5 | 2: no React in the team | 3: most memory in the cited test | 3.55 |
| .NET MAUI | 3: `SemanticProperties`; less mature a11y tooling | 4: built-in `SecureStorage`, `WebAuthenticator` | 3: XAML + MVVM + platform quirks | 4: `dotnet publish` in Docker | 3: smaller community | 3: smaller ecosystem | 4: follows .NET releases | 3: C# known by the server owner, not by the mobile owner | 3 | 3.30 |
| Capacitor | 3: depends on WebView and device | 3: WebView attack surface; plugins for secure storage | 4: web skills | 4: Gradle in Docker | 3: two layers (web + native shell) to maintain | 4: Capacitor plugins | 5: 9.0.0 on 2026-11-30 | 3: web skills reused | 3 | 3.45 |

**Reading the result, honestly.** Flutter and Kotlin + Compose are close (4.45 vs 4.30). On pure technical criteria, Compose is better: if we remove the team factor and the learning curve, Compose scores 4.87 and Flutter 4.40. **Flutter wins because of the people who will build it**: no one has written a mobile app, and Flutter is the shortest path from zero to a working, accessible, secure app in three weeks. We keep Compose as the fallback for this reason.

## 5. Benchmarks

### 5.1 Cited: Flutter vs React Native vs native (SynergyBoat, 2025)

Source: SynergyBoat, "Flutter vs React Native vs Native: 2025 Performance Benchmark", published 2025-08-31. The same app (a flashcard app) was built three times; a list benchmark scrolls 100 items, 3 runs each. Android device: Samsung Galaxy Z Fold 6 (Snapdragon 8 Gen 3, 12 GB RAM, 120 Hz screen). Native = Kotlin + Jetpack Compose. React Native used Expo.

| Android metric | Flutter | React Native (Expo) | Native (Kotlin + Compose) |
| --- | --- | --- | --- |
| Time to first frame | **10.33 ms** | 15.31 ms | 16 ms |
| Frames per second (max 120) | 117.75 | 115 | **119.84** |
| Dropped frames | 0 % | 0 % | 0.038 % |
| Memory increase (PSS) | 14.0 MB | 32.98 MB | **6.33 MB** |
| App size | 41.6 MB | 52.1 MB | **13.3 MB** |
| Build time | 18.50 s | 19.70 s | **11.52 s** |

Limits, stated by the authors and by us: SynergyBoat is an app agency, not a lab; one device per OS; framework versions are not given; Flutter's frame timings are measured differently (not capped by v-sync); React Native was profiled over the classic bridge. We use it for **trends** only: all three reach smooth scrolling; native is lightest; Flutter's app is about 3x bigger than native but starts as fast or faster; React Native uses the most memory.

What it means for us: an app that lists workflows and toggles them will be smooth with any of them. A ~40 MB `.apk` is acceptable for a school project installed by `.apk` file.

### 5.2 Cited: usage and satisfaction

Stack Overflow Developer Survey **2024**, "Other frameworks and libraries" (the 2025 and 2026 surveys no longer publish this table; we checked):

| Framework | Used by |
| --- | --- |
| **Flutter** | **9.4 %** |
| React Native | 8.4 % |
| .NET MAUI | 3.1 % |
| Ionic | 2.5 % |
| Capacitor | 1.8 % |

Stack Overflow Developer Survey **2026**, languages:

| Language | Used by | Admired |
| --- | --- | --- |
| C# | 27.1 % | 50.0 % |
| Kotlin | 10.8 % | 43.1 % |
| Dart | 4.9 % | 42.3 % |

Dart alone is a small language, but almost all of its users write Flutter; Flutter itself was the most used cross-platform framework in the last survey that measured it.

### 5.3 Measured by us

Nothing measured yet: the Flutter SDK is not installed on our machines today, and an honest startup or size measurement needs a release `.apk` on a real phone. Task **M1** (Flutter spike tested with TalkBack) will record, in `explorations/` (server+web+db+mobile demo):

- release `.apk` size (`flutter build apk --release --analyze-size`);
- time to build the `.apk` in Docker;
- TalkBack walkthrough of a list with a toggle, and the result of the automatic guideline tests (5.4).

### 5.4 Accessibility checks available in Flutter (documented)

Flutter's test library can assert accessibility rules in normal widget tests, so they run in CI:

- `meetsGuideline(androidTapTargetGuideline)`: tap targets at least 48x48;
- `meetsGuideline(labeledTapTargetGuideline)`: every tappable element has a label;
- `meetsGuideline(textContrastGuideline)`: text contrast meets WCAG AA.

The `Semantics` widget adds labels, roles and states to custom widgets for TalkBack.

## 6. Libraries we will use for our tasks

Versions and scores checked on pub.dev on 2026-12-01. "Points" is pub.dev's quality score (max 160). Downloads are for the last 30 days.

| Our task | Package | Latest / date | Points / downloads | Note |
| --- | --- | --- | --- | --- |
| OAuth2 / OIDC login with PKCE | `flutter_appauth` | 13.1.0 / 2026-11-26 | 160 / 520 k | Wraps AppAuth-Android: system browser, PKCE, redirect handling |
| Secure token storage | `flutter_secure_storage` | 11.2.0 / 2026-09-16 | 160 / 6.6 M | Android Keystore-backed |
| HTTP client | `dio` | 5.11.1 / 2026-09-04 | 160 / 5.5 M | Interceptors for adding and refreshing tokens |
| API client from OpenAPI | `swagger_parser` | 2.4.0 / 2026-11-24 | 160 / 135 k | Generates Dart models and clients from our OpenAPI file. Alternative: OpenAPI Generator `dart-dio` |
| JSON models | `json_serializable` + `freezed` | 6.15.2 / 2026-10-20; 4.0.3 / 2026-10-17 | 160 / 4.4 M; 160 / 3.0 M | Typed, immutable models |
| State management | `flutter_riverpod` | 3.5.0 / 2026-11-06 | 140 / 4.5 M | Or plain `ChangeNotifier`, as in Flutter's architecture guide |
| Navigation | `go_router` | 18.1.5 / 2026-11-30 | 150 / 5.7 M | Maintained by the Flutter team; handles OAuth redirect deep links |
| Translations FR/EN | `flutter_localizations` (SDK) + `intl` | intl 0.20.3 / 2026-06-25 | 160 / 14.2 M | ARB files, code generated by `flutter gen-l10n` |
| Server address setting | `shared_preferences` | 2.5.6 / 2026-10-05 | 160 / 9.7 M | Non-secret settings only |
| A11y checks | `flutter_test` guidelines (SDK), `accessibility_tools` | 3.0.0 / 2026-09-11 | 160 / 617 k | Debug overlay that flags missing labels and small targets |
| `.apk` in Docker | `ghcr.io/cirruslabs/flutter` image | repo updated 2026-11-20 | n/a | Flutter + Android SDK in one image |

Every package above scores at least 140/160 on pub.dev and was updated in 2026. For comparison, Compose has official Google libraries for the same tasks (AppAuth-Android, Jetpack DataStore, Navigation); React Native relies on community packages (`react-native-app-auth`, `react-native-keychain`).

## 7. Maintenance and handover

- **One tool:** the `flutter` CLI creates, runs, tests, analyses and builds the app. A newcomer needs the SDK (or the Docker image) and `flutter run`.
- **Typing:** Dart is statically typed with sound null safety; `flutter analyze` with the official lints runs in CI.
- **Structure:** we follow Flutter's official app architecture guide (UI layer with views and view models, data layer with repositories and services). It gives a newcomer a known layout.
- **Readability:** UI is a tree of widgets in Dart code. It reads like nested components, which web developers know.
- **Docs:** docs.flutter.dev, API reference, codelabs; documentation is versioned per release (current docs cover Flutter 3.50).
- **Hiring pool:** larger than any other cross-platform option in the last survey that measured it (9.4 %), smaller than native Android developers.
- **Pinned version:** the Flutter version is fixed in the Dockerfile so every member and CI build with the same SDK.

## 8. Ecosystem health

| | Flutter | Kotlin + Compose | React Native | .NET MAUI | Capacitor |
| --- | --- | --- | --- | --- | --- |
| Latest stable | 3.50.1 (2026-11-20), Dart 3.14.0 | Kotlin 2.4.21 (2026-10-08), Compose BOM 2026.11.01 | 0.88.1 (2026-10-27) | 11.0.10 (2026-11-11) | 9.0.0 (2026-11-30) |
| Release activity | 39 stable releases (incl. hotfixes) in 12 months; a new minor about every quarter | Kotlin: 2.4.20 and 2.4.21 in two months | Minor every ~2 months | Follows .NET | Active |
| Support policy | Only the latest stable gets fixes | Android official stack | Recent minors only | Follows .NET support (LTS/STS) | Latest major |
| GitHub | flutter/flutter: 181.5 k stars, 2,500+ contributors | JetBrains/kotlin: 53.7 k stars | facebook/react-native: 127 k stars | dotnet/maui: 23.3 k stars | ionic-team/capacitor |
| Backing | Google | Google + JetBrains | Meta | Microsoft | Ionic (OutSystems) |

All five are alive. Flutter's fast cadence is why we pin the SDK version.

## 9. Team factor

- **No one in the team has ever developed for mobile.** This is the main fact behind this decision. Whatever we pick, the mobile owner learns a new field during the MVP.
- **Flutter is the simplest entry point for us:**
  - one codebase and one language for the whole app, with no Gradle or Android lifecycle to learn on day one;
  - a simple model: everything is a widget, composed like components in the web client;
  - **hot reload** shows a change in about a second without losing the app state, which makes learning by trying fast;
  - **Dart is close to C# and Java** (classes, generics, `async`/`await`, null safety), so the server owner, who knows C#, can review mobile code.
- With **Kotlin + Compose**, the mobile owner would learn Kotlin, Gradle and Android at the same time.
- With **React Native**, they would also learn React, which nobody in the team uses (the web client is Svelte).
- With **.NET MAUI**, the language matches the server owner, but the mobile owner would still learn XAML, MVVM and MAUI's platform specifics, and MAUI's community is the smallest.
- Everyone already knows SQL and HTTP, so the data side of the app (calling the API, showing lists) is familiar in every option.

## 10. Decision

**Flutter.** It is the fastest path for a team with no mobile experience to a secure (PKCE + Keystore through mature packages), accessible (semantics tree, guideline tests in CI) Android app. One codebase, hot reload and a language close to C# reduce the risk of the mobile client falling behind the web client, which would lower our feature count. Its packages for our exact tasks all score at least 140/160 on pub.dev and were updated in 2026.

**Fallback: Kotlin + Jetpack Compose.** It is technically stronger (best TalkBack support, smallest app) and would be our choice with an experienced Android developer. We switch if the M1 spike shows that TalkBack cannot read our Flutter screens correctly, or that the `.apk` cannot be built reliably.

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Custom widgets are silent for TalkBack (Flutter draws its own UI) | Use Material widgets first; `Semantics` on custom ones; guideline tests in CI; TalkBack check in M1 on a real phone |
| Building the `.apk` in Docker fails or is slow (large image) | Prove it in week 1–2 (M5); cache the image; roadmap fallback: build outside Docker for the MVP and document it |
| Dart is new to the team | Official codelabs; server owner reviews (C#-like syntax); keep state management simple |
| OAuth redirect back to the app is mis-configured (SEC-AUTH) | `flutter_appauth` with PKCE and a custom scheme; test with GitHub login early (M3) |
| Fast Flutter releases break the build | Pin the Flutter version in the Dockerfile; upgrade deliberately |
| Mobile offers fewer services than web (feature count drops) | Mobile reads the catalogue from `about.json`, so new services appear without mobile code |

## 12. Sources

- SynergyBoat, Flutter vs React Native vs Native 2025 benchmark: https://www.synergyboat.com/blog/flutter-vs-react-native-vs-native-performance-benchmark-2025
- Stack Overflow Developer Survey 2024 (other frameworks): https://survey.stackoverflow.co/2024/technology
- Stack Overflow Developer Survey 2026 (languages): https://survey.stackoverflow.co/2026/technology/data
- Flutter release list (versions, dates, Dart version): https://storage.googleapis.com/flutter_infra_release/releases/releases_linux.json
- Flutter accessibility: https://docs.flutter.dev/ui/accessibility
- Flutter `meetsGuideline`: https://api.flutter.dev/flutter/flutter_test/meetsGuideline.html
- Flutter app size: https://docs.flutter.dev/perf/app-size
- Flutter app architecture guide: https://docs.flutter.dev/app-architecture
- pub.dev packages (versions, points, downloads): https://pub.dev/packages/flutter_appauth, https://pub.dev/packages/flutter_secure_storage, https://pub.dev/packages/dio, https://pub.dev/packages/swagger_parser, https://pub.dev/packages/go_router, https://pub.dev/packages/flutter_riverpod, https://pub.dev/packages/intl, https://pub.dev/packages/accessibility_tools
- Flutter Docker image: https://github.com/cirruslabs/docker-images-flutter
- Kotlin releases: https://github.com/JetBrains/kotlin/releases ; Compose BOM: https://developer.android.com/develop/ui/compose/bom
- React Native releases: https://github.com/facebook/react-native/releases
- .NET MAUI releases: https://github.com/dotnet/maui/releases
- Capacitor releases: https://github.com/ionic-team/capacitor/releases

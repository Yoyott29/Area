<svelte:head>
  <title>Mobile client - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="mobile-client-android">Mobile client (Android)</h1>
<p><strong>Decision: Flutter (Dart).</strong> Runner-up and fallback: Kotlin + Jetpack Compose. Last reviewed: 2026-12-01.</p>

<h2 id="current-state">Current state (14 December 2026)</h2>
<p>The app lists the automations of an account, switches them on or off and shows what they did. Automations are built on the web client: building is kept out of the mobile client by requirement. Details for developers: <a href="https://github.com/Yoyott29/Area/blob/dev/src/mobile/README.md" rel="nofollow"><code>src/mobile/README.md</code></a>; demo script: <a href="https://github.com/Yoyott29/Area/blob/dev/src/mobile/DEMO.md" rel="nofollow"><code>src/mobile/DEMO.md</code></a>; task progress: <a href="https://github.com/Yoyott29/Area/blob/dev/src/mobile/DOC.md" rel="nofollow"><code>src/mobile/DOC.md</code></a>.</p>
<table>
<thead>
<tr>
<th>Screen</th>
<th>What the user does</th>
<th>API</th>
</tr>
</thead>
<tbody>
<tr>
<td>Server address</td>
<td>Types the address of the server; it is checked, then saved</td>
<td><code>GET /about.json</code></td>
</tr>
<tr>
<td>Register, log in</td>
<td>Email and password (8 to 128 characters)</td>
<td><code>POST /auth/register</code>, <code>POST /auth/login</code></td>
</tr>
<tr>
<td>Automations</td>
<td>Sees the trigger, the state and the last run of each automation; switches it on or off</td>
<td><code>GET /areas</code>, <code>PATCH /areas/&#123;id&#125;</code></td>
</tr>
<tr>
<td>Executions</td>
<td>Sees the status of each run and of each step, with the error message; <strong>Check now</strong> runs the automation at once</td>
<td><code>GET /areas/&#123;id&#125;/runs</code>, <code>POST /areas/&#123;id&#125;/runs</code></td>
</tr>
</tbody>
</table>
<ul>
<li><strong>Languages:</strong> every screen has <strong>FR</strong> and <strong>EN</strong> buttons. Until one is tapped, the app follows the language of the phone (French, otherwise English); the choice is saved. All text goes through <code>lib/l10n/app_en.arb</code> and <code>app_fr.arb</code>, and server validation errors are rewritten in the language of the app from their codes.</li>
<li><strong>Session:</strong> the login token is kept in the Android Keystore (<code>flutter_secure_storage</code>) and lasts 24 hours. An expired or rejected token logs the user out, and so does changing the server address.</li>
<li><strong>Look:</strong> the same colours and headings as the web client, with the app name and icon. Dark theme only.</li>
<li><strong>Delivery:</strong> Docker Compose builds the release <code>.apk</code> (<code>docker compose --profile mobile up --build</code>) and serves it on port 8082. A fixed signing key, kept out of Git, lets a new <code>.apk</code> update the installed app.</li>
<li><strong>Checks:</strong> the <code>mobile</code> CI job runs <code>dart format</code>, <code>flutter analyze</code> and <code>flutter test</code> on every contribution. The tests include automated accessibility guidelines (contrast, tap target size, labels) on the server address, login, automations and executions screens.</li>
</ul>
<h3 id="current-state-limits">Known limits and next steps</h3>
<ul>
<li>No OAuth2 connection screen yet (M7, #58): the server has no route that lists the connections of a user.</li>
<li>No login with an external identity provider yet (M3, OIDC with PKCE): the server has no OIDC route.</li>
<li>The GitHub comment and Gmail nodes are shown with their technical type, not a readable name.</li>
<li>The error message of a failed step is shown as the server wrote it, in one language.</li>
<li>TalkBack was checked by hand on a real phone before the new look and the language buttons; large font sizes and keyboard navigation are not checked yet. Both go into the accessibility audit report.</li>
</ul>
<h3 id="current-state-screen-reader">Screen reader labels (1 January 2027)</h3>
<ul>
<li><strong>Labelled in the code:</strong> each automation tile is one button that reads its name, trigger, state and last run, followed by its own switch. Each execution entry reads its status, date and number of steps. Each step of an execution is merged into one announcement. The top bar buttons have tooltips, and the language buttons are named Français and English.</li>
<li><strong>To confirm on a device with TalkBack:</strong> the reading order on the automations and executions screens; that an automation tile opens on double tap and its switch is reached separately; how an execution entry announces that it is expanded or collapsed; the language buttons and the selected one.</li>
<li><strong>Not run:</strong> these changes were written on a machine with no Flutter or Dart toolchain and no device, so they were neither compiled, tested nor heard. The TalkBack pass remains a manual task.</li>
</ul>
<h2
  id="1-scope-what-the-mobile-app-must-do-in-area"
>1. Scope: what the mobile app must do in AREA</h2>
<p>The requirements give the mobile client a smaller role than the web client: it <strong>consumes and monitors</strong> workflows; building them is web only. The app must:</p>
<ul>
<li>let the user set the <strong>server address</strong> (requirement “Clients & Server”);</li>
<li>log in with a password or OpenID Connect, securely: PKCE, tokens in secure storage (SEC-AUTH);</li>
<li>connect services through OAuth2 (the browser opens the provider page);</li>
<li>list workflows, <strong>enable / disable</strong> them, and show <strong>executions</strong> (what ran, what failed);</li>
<li>reach <strong>WCAG 2.1 AA</strong> (checked with TalkBack) and work in <strong>French and English</strong>;</li>
<li>be produced as an installable <strong><code>.apk</code> by Docker Compose</strong>;</li>
<li>offer the same services as the web client: the requirements count features “based on the less complete client”.</li>
</ul>
<p>iOS is a bonus, not a requirement; we do not target it, but a cross-platform tool keeps the door open.</p>
<h2 id="2-criteria">2. Criteria</h2>
<p>C1 to C4 come from the first version of this document. C5 to C8 were added after review. C9 is kept low on purpose.</p>
<table>
<thead>
<tr>
<th>#</th>
<th>Criterion</th>
<th>Weight</th>
<th>Why it matters for us</th>
</tr>
</thead>
<tbody>
<tr>
<td>C1</td>
<td>Accessibility (TalkBack)</td>
<td>20 %</td>
<td>WCAG AA is audited on mobile too, with a report.</td>
</tr>
<tr>
<td>C2</td>
<td>Security</td>
<td>15 %</td>
<td>OAuth2/OIDC on a phone (PKCE, redirect handling) and token storage in the Android Keystore.</td>
</tr>
<tr>
<td>C3</td>
<td>Learning curve for first-time mobile developers</td>
<td>15 %</td>
<td>No one in the team has ever built a mobile app (section 9).</td>
</tr>
<tr>
<td>C4</td>
<td>Installable app built in Docker</td>
<td>10 %</td>
<td>Hard requirement: Compose must produce the <code>.apk</code>.</td>
</tr>
<tr>
<td>C5</td>
<td><strong>Maintainability / handover</strong></td>
<td>10 %</td>
<td>Typed language, one project structure, readable UI code, docs, hiring pool.</td>
</tr>
<tr>
<td>C6</td>
<td><strong>Libraries for our tasks</strong></td>
<td>10 %</td>
<td>OAuth2 PKCE, secure storage, HTTP client, OpenAPI client generation, i18n, navigation.</td>
</tr>
<tr>
<td>C7</td>
<td><strong>Alive / recent updates</strong></td>
<td>5 %</td>
<td>Android changes every year; the tool must follow. Low weight: all options are active.</td>
</tr>
<tr>
<td>C8</td>
<td><strong>Team factor</strong></td>
<td>10 %</td>
<td>What the team already knows (C#, Svelte, SQL) and does not know (mobile).</td>
</tr>
<tr>
<td>C9</td>
<td>Performance</td>
<td>5 %</td>
<td>Our screens are lists and toggles. Any option is fast enough.</td>
</tr>
</tbody>
</table>
<p><strong>How weights were chosen:</strong> accessibility is graded and hard to fix late (20 %). Security and the learning curve get 15 % each because the mobile owner must deliver secure login (SEC-AUTH) in a new field. The <code>.apk</code> requirement is pass/fail, so 10 % is enough to separate “easy” from “possible”.</p>
<h2 id="3-options-considered">3. Options considered</h2>
<ul>
<li><strong>Flutter.</strong> Google’s UI toolkit. One Dart codebase, its own rendering engine, a widget tree for UI, hot reload. Builds Android (and iOS) apps. Accessibility goes through a semantics tree that Android exposes to TalkBack.</li>
<li><strong>Kotlin + Jetpack Compose.</strong> Android’s official native stack. Best platform integration and the smallest app, but requires Kotlin, Gradle and the Android lifecycle.</li>
<li><strong>React Native.</strong> Native widgets driven by JavaScript/React. Large ecosystem, but it assumes React knowledge.</li>
<li><strong>.NET MAUI.</strong> Microsoft’s cross-platform UI in C# and XAML. Uses the language the server owner knows.</li>
<li><strong>Capacitor.</strong> Wraps a web app in a native WebView. Could reuse web code, but our web client is Svelte, not designed for mobile screens, and WebView accessibility varies.</li>
</ul>
<p>Eliminated early: <strong>PWA</strong> (no <code>.apk</code> without a wrapper, no Keystore-backed secure storage).</p>
<h2 id="4-comparison">4. Comparison</h2>
<p>Scores from 1 (poor) to 5 (excellent). The weighted total is out of 5.</p>
<table>
<thead>
<tr>
<th>Option</th>
<th>C1 A11y (20)</th>
<th>C2 Security (15)</th>
<th>C3 Learning (15)</th>
<th>C4 APK in Docker (10)</th>
<th>C5 Handover (10)</th>
<th>C6 Libraries (10)</th>
<th>C7 Alive (5)</th>
<th>C8 Team (10)</th>
<th>C9 Perf (5)</th>
<th><strong>Total</strong></th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Flutter</strong></td>
<td>4: Material widgets have semantics; custom widgets need <code>Semantics</code>; a11y checks in widget tests</td>
<td><strong>5</strong>: <code>flutter_appauth</code> (PKCE), <code>flutter_secure_storage</code> (Keystore)</td>
<td><strong>5</strong>: one language, one CLI, hot reload, simple widget model</td>
<td>4: community Docker image; must be proven early</td>
<td>4: typed Dart, <code>flutter analyze</code>, official architecture guide</td>
<td>5: pub.dev packages for every task, 160/160 scores</td>
<td>5: monthly releases</td>
<td><strong>4</strong>: no mobile experience, but Dart is close to C#/Java</td>
<td>4: fastest first frame in the cited test; bigger app</td>
<td><strong>4.45</strong></td>
</tr>
<tr>
<td>Kotlin + Compose</td>
<td><strong>5</strong>: native TalkBack, Compose semantics</td>
<td>5: AppAuth-Android, Keystore</td>
<td>3: Kotlin + Gradle + Android lifecycle, all new</td>
<td><strong>5</strong>: Gradle in Docker is standard</td>
<td>4: official architecture guides; Gradle complexity</td>
<td>5: official Android libraries</td>
<td>5</td>
<td>2: Kotlin and Android new to all</td>
<td><strong>5</strong>: smallest app, least memory</td>
<td>4.30</td>
</tr>
<tr>
<td>React Native</td>
<td>4: accessibility props map to native views</td>
<td>4: <code>react-native-app-auth</code>, Keychain/Keystore libraries; large npm surface</td>
<td>3: needs React, which the team does not use</td>
<td>4: Gradle in Docker, or Expo cloud builds</td>
<td>3: JS churn, upgrades are known to be painful</td>
<td>4: big but uneven</td>
<td>5</td>
<td>2: no React in the team</td>
<td>3: most memory in the cited test</td>
<td>3.55</td>
</tr>
<tr>
<td>.NET MAUI</td>
<td>3: <code>SemanticProperties</code>; less mature a11y tooling</td>
<td>4: built-in <code>SecureStorage</code>, <code>WebAuthenticator</code></td>
<td>3: XAML + MVVM + platform quirks</td>
<td>4: <code>dotnet publish</code> in Docker</td>
<td>3: smaller community</td>
<td>3: smaller ecosystem</td>
<td>4: follows .NET releases</td>
<td>3: C# known by the server owner, not by the mobile owner</td>
<td>3</td>
<td>3.30</td>
</tr>
<tr>
<td>Capacitor</td>
<td>3: depends on WebView and device</td>
<td>3: WebView attack surface; plugins for secure storage</td>
<td>4: web skills</td>
<td>4: Gradle in Docker</td>
<td>3: two layers (web + native shell) to maintain</td>
<td>4: Capacitor plugins</td>
<td>5: 9.0.0 on 2026-11-30</td>
<td>3: web skills reused</td>
<td>3</td>
<td>3.45</td>
</tr>
</tbody>
</table>
<p><strong>Reading the result, honestly.</strong> Flutter and Kotlin + Compose are close (4.45 vs 4.30). On pure technical criteria, Compose is better: if we remove the team factor and the learning curve, Compose scores 4.87 and Flutter 4.40. <strong>Flutter wins because of the people who will build it</strong>: no one has written a mobile app, and Flutter is the shortest path from zero to a working, accessible, secure app in three weeks. We keep Compose as the fallback for this reason.</p>
<h2 id="5-benchmarks">5. Benchmarks</h2>
<h3
  id="51-cited-flutter-vs-react-native-vs-native-synergyboat-2025"
>5.1 Cited: Flutter vs React Native vs native (SynergyBoat, 2025)</h3>
<p>Source: SynergyBoat, “Flutter vs React Native vs Native: 2025 Performance Benchmark”, published 2025-08-31. The same app (a flashcard app) was built three times; a list benchmark scrolls 100 items, 3 runs each. Android device: Samsung Galaxy Z Fold 6 (Snapdragon 8 Gen 3, 12 GB RAM, 120 Hz screen). Native = Kotlin + Jetpack Compose. React Native used Expo.</p>
<table>
<thead>
<tr>
<th>Android metric</th>
<th>Flutter</th>
<th>React Native (Expo)</th>
<th>Native (Kotlin + Compose)</th>
</tr>
</thead>
<tbody>
<tr>
<td>Time to first frame</td>
<td><strong>10.33 ms</strong></td>
<td>15.31 ms</td>
<td>16 ms</td>
</tr>
<tr>
<td>Frames per second (max 120)</td>
<td>117.75</td>
<td>115</td>
<td><strong>119.84</strong></td>
</tr>
<tr>
<td>Dropped frames</td>
<td>0 %</td>
<td>0 %</td>
<td>0.038 %</td>
</tr>
<tr>
<td>Memory increase (PSS)</td>
<td>14.0 MB</td>
<td>32.98 MB</td>
<td><strong>6.33 MB</strong></td>
</tr>
<tr>
<td>App size</td>
<td>41.6 MB</td>
<td>52.1 MB</td>
<td><strong>13.3 MB</strong></td>
</tr>
<tr>
<td>Build time</td>
<td>18.50 s</td>
<td>19.70 s</td>
<td><strong>11.52 s</strong></td>
</tr>
</tbody>
</table>
<p>Limits, stated by the authors and by us: SynergyBoat is an app agency, not a lab; one device per OS; framework versions are not given; Flutter’s frame timings are measured differently (not capped by v-sync); React Native was profiled over the classic bridge. We use it for <strong>trends</strong> only: all three reach smooth scrolling; native is lightest; Flutter’s app is about 3x bigger than native but starts as fast or faster; React Native uses the most memory.</p>
<p>What it means for us: an app that lists workflows and toggles them will be smooth with any of them. A ~40 MB <code>.apk</code> is acceptable for a school project installed by <code>.apk</code> file.</p>
<h3 id="52-cited-usage-and-satisfaction">5.2 Cited: usage and satisfaction</h3>
<p>Stack Overflow Developer Survey <strong>2024</strong>, “Other frameworks and libraries” (the 2025 and 2026 surveys no longer publish this table; we checked):</p>
<table>
<thead>
<tr>
<th>Framework</th>
<th>Used by</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>Flutter</strong></td>
<td><strong>9.4 %</strong></td>
</tr>
<tr>
<td>React Native</td>
<td>8.4 %</td>
</tr>
<tr>
<td>.NET MAUI</td>
<td>3.1 %</td>
</tr>
<tr>
<td>Ionic</td>
<td>2.5 %</td>
</tr>
<tr>
<td>Capacitor</td>
<td>1.8 %</td>
</tr>
</tbody>
</table>
<p>Stack Overflow Developer Survey <strong>2026</strong>, languages:</p>
<table>
<thead>
<tr>
<th>Language</th>
<th>Used by</th>
<th>Admired</th>
</tr>
</thead>
<tbody>
<tr>
<td>C#</td>
<td>27.1 %</td>
<td>50.0 %</td>
</tr>
<tr>
<td>Kotlin</td>
<td>10.8 %</td>
<td>43.1 %</td>
</tr>
<tr>
<td>Dart</td>
<td>4.9 %</td>
<td>42.3 %</td>
</tr>
</tbody>
</table>
<p>Dart alone is a small language, but almost all of its users write Flutter; Flutter itself was the most used cross-platform framework in the last survey that measured it.</p>
<h3 id="53-measured-by-us">5.3 Measured by us</h3>
<p>Measured on 2026-12-06 with the demo app in <code>explorations/mobile/</code>, built with <code>docker build --no-cache</code> from the image <code>ghcr.io/cirruslabs/flutter:stable</code> (Flutter 3.44.0, Dart 3.12.0), on one developer laptop. One run each, so treat the times as an order of magnitude.</p>
<table>
<thead>
<tr><th>Build</th><th>Command</th><th>Build time</th><th>.apk size</th></tr>
</thead>
<tbody>
<tr><td>Debug (what the demo Dockerfile ships today)</td><td><code>flutter build apk --debug</code></td><td>504 s</td><td>146 MB</td></tr>
<tr><td>Release, all architectures, real app (<code>src/mobile/</code>), built by Docker Compose (task M5)</td><td><code>docker compose --profile mobile build --no-cache client_mobile</code> (Flutter 3.44.0 pinned)</td><td>268 s</td><td>51.3 MB</td></tr>
<tr><td>Release, arm64 only</td><td><code>flutter build apk --release --analyze-size --target-platform android-arm64</code></td><td>461 s</td><td><strong>16.6 MB</strong></td></tr>
</tbody>
</table>
<ul>
<li>Pulling the Flutter image the first time took about 388 s. It is not included in the build times above.</li>
<li>Do not compare the 16.6 MB with the 41.6 MB cited in 5.1: that benchmark measured a different app, and our demo has a single screen and one CPU architecture. The real app will be bigger.</li>
<li>The demo Dockerfile builds a debug <code>.apk</code>. The delivered <code>.apk</code> must be a release build (task M5).</li>
<li>The demo needs the Docker Compose v2 plugin (<code>docker compose</code>; on Ubuntu 24.04: <code>sudo apt install docker-compose-v2</code>). Checked on 2026-12-07 from a clean copy: database, server and web start, the click is stored and survives a restart, and the demo <code>.apk</code> is served on <code>:8081/client.apk</code>.</li>
</ul>
<p><p>The real app (address screen) was installed from its <code>.apk</code> on a physical Android phone and connected to a server on the local network (2026-12-06).</p>
<p><strong>TalkBack result (2026-12-06, tested by the mobile owner on a physical phone):</strong> every element of the server address screen (title, text field, button, status and error messages) is read correctly. The automatic guideline tests (5.4) also pass on this screen. Not tested yet: a list with a toggle, which comes with task M4, and the phone model and Android version are not recorded here (to add for the accessibility audit report).</p>
<h3
  id="54-accessibility-checks-available-in-flutter-documented"
>5.4 Accessibility checks available in Flutter (documented)</h3>
<p>Flutter’s test library can assert accessibility rules in normal widget tests, so they run in CI:</p>
<ul>
<li><code>meetsGuideline(androidTapTargetGuideline)</code>: tap targets at least 48x48;</li>
<li><code>meetsGuideline(labeledTapTargetGuideline)</code>: every tappable element has a label;</li>
<li><code>meetsGuideline(textContrastGuideline)</code>: text contrast meets WCAG AA.</li>
</ul>
<p>The <code>Semantics</code> widget adds labels, roles and states to custom widgets for TalkBack.</p>
<h2
  id="6-libraries-we-will-use-for-our-tasks"
>6. Libraries we will use for our tasks</h2>
<p>Versions and scores checked on pub.dev on 2026-12-01. “Points” is pub.dev’s quality score (max 160). Downloads are for the last 30 days.</p>
<table>
<thead>
<tr>
<th>Our task</th>
<th>Package</th>
<th>Latest / date</th>
<th>Points / downloads</th>
<th>Note</th>
</tr>
</thead>
<tbody>
<tr>
<td>OAuth2 / OIDC login with PKCE</td>
<td><code>flutter_appauth</code></td>
<td>13.1.0 / 2026-11-26</td>
<td>160 / 520 k</td>
<td>Wraps AppAuth-Android: system browser, PKCE, redirect handling</td>
</tr>
<tr>
<td>Secure token storage</td>
<td><code>flutter_secure_storage</code></td>
<td>11.2.0 / 2026-09-16</td>
<td>160 / 6.6 M</td>
<td>Android Keystore-backed</td>
</tr>
<tr>
<td>HTTP client</td>
<td><code>dio</code></td>
<td>5.11.1 / 2026-09-04</td>
<td>160 / 5.5 M</td>
<td>Interceptors for adding and refreshing tokens</td>
</tr>
<tr>
<td>API client from OpenAPI</td>
<td><code>swagger_parser</code></td>
<td>2.4.0 / 2026-11-24</td>
<td>160 / 135 k</td>
<td>Generates Dart models and clients from our OpenAPI file. Alternative: OpenAPI Generator <code>dart-dio</code></td>
</tr>
<tr>
<td>JSON models</td>
<td><code>json_serializable</code> + <code>freezed</code></td>
<td>6.15.2 / 2026-10-20; 4.0.3 / 2026-10-17</td>
<td>160 / 4.4 M; 160 / 3.0 M</td>
<td>Typed, immutable models</td>
</tr>
<tr>
<td>State management</td>
<td><code>flutter_riverpod</code></td>
<td>3.5.0 / 2026-11-06</td>
<td>140 / 4.5 M</td>
<td>Or plain <code>ChangeNotifier</code>, as in Flutter’s architecture guide</td>
</tr>
<tr>
<td>Navigation</td>
<td><code>go_router</code></td>
<td>18.1.5 / 2026-11-30</td>
<td>150 / 5.7 M</td>
<td>Maintained by the Flutter team; handles OAuth redirect deep links</td>
</tr>
<tr>
<td>Translations FR/EN</td>
<td><code>flutter_localizations</code> (SDK) + <code>intl</code></td>
<td>intl 0.20.3 / 2026-06-25</td>
<td>160 / 14.2 M</td>
<td>ARB files, code generated by <code>flutter gen-l10n</code></td>
</tr>
<tr>
<td>Server address setting</td>
<td><code>shared_preferences</code></td>
<td>2.5.6 / 2026-10-05</td>
<td>160 / 9.7 M</td>
<td>Non-secret settings only</td>
</tr>
<tr>
<td>A11y checks</td>
<td><code>flutter_test</code> guidelines (SDK), <code>accessibility_tools</code></td>
<td>3.0.0 / 2026-09-11</td>
<td>160 / 617 k</td>
<td>Debug overlay that flags missing labels and small targets</td>
</tr>
<tr>
<td><code>.apk</code> in Docker</td>
<td><code>ghcr.io/cirruslabs/flutter</code> image</td>
<td>repo updated 2026-11-20</td>
<td>n/a</td>
<td>Flutter + Android SDK in one image</td>
</tr>
</tbody>
</table>
<p>Every package above scores at least 140/160 on pub.dev and was updated in 2026. For comparison, Compose has official Google libraries for the same tasks (AppAuth-Android, Jetpack DataStore, Navigation); React Native relies on community packages (<code>react-native-app-auth</code>, <code>react-native-keychain</code>).</p>
<h2 id="7-maintenance-and-handover">7. Maintenance and handover</h2>
<ul>
<li><strong>One tool:</strong> the <code>flutter</code> CLI creates, runs, tests, analyses and builds the app. A newcomer needs the SDK (or the Docker image) and <code>flutter run</code>.</li>
<li><strong>Typing:</strong> Dart is statically typed with sound null safety; <code>flutter analyze</code> with the official lints runs in CI.</li>
<li><strong>Structure:</strong> we follow Flutter’s official app architecture guide (UI layer with views and view models, data layer with repositories and services). It gives a newcomer a known layout.</li>
<li><strong>Readability:</strong> UI is a tree of widgets in Dart code. It reads like nested components, which web developers know.</li>
<li><strong>Docs:</strong> docs.flutter.dev, API reference, codelabs; documentation is versioned per release (current docs cover Flutter 3.50).</li>
<li><strong>Hiring pool:</strong> larger than any other cross-platform option in the last survey that measured it (9.4 %), smaller than native Android developers.</li>
<li><strong>Pinned version:</strong> the Flutter version is fixed in the Dockerfile so every member and CI build with the same SDK.</li>
</ul>
<h2 id="8-ecosystem-health">8. Ecosystem health</h2>
<table>
<thead>
<tr>
<th></th>
<th>Flutter</th>
<th>Kotlin + Compose</th>
<th>React Native</th>
<th>.NET MAUI</th>
<th>Capacitor</th>
</tr>
</thead>
<tbody>
<tr>
<td>Latest stable</td>
<td>3.50.1 (2026-11-20), Dart 3.14.0</td>
<td>Kotlin 2.4.21 (2026-10-08), Compose BOM 2026.11.01</td>
<td>0.88.1 (2026-10-27)</td>
<td>11.0.10 (2026-11-11)</td>
<td>9.0.0 (2026-11-30)</td>
</tr>
<tr>
<td>Release activity</td>
<td>39 stable releases (incl. hotfixes) in 12 months; a new minor about every quarter</td>
<td>Kotlin: 2.4.20 and 2.4.21 in two months</td>
<td>Minor every ~2 months</td>
<td>Follows .NET</td>
<td>Active</td>
</tr>
<tr>
<td>Support policy</td>
<td>Only the latest stable gets fixes</td>
<td>Android official stack</td>
<td>Recent minors only</td>
<td>Follows .NET support (LTS/STS)</td>
<td>Latest major</td>
</tr>
<tr>
<td>GitHub</td>
<td>flutter/flutter: 181.5 k stars, 2,500+ contributors</td>
<td>JetBrains/kotlin: 53.7 k stars</td>
<td>facebook/react-native: 127 k stars</td>
<td>dotnet/maui: 23.3 k stars</td>
<td>ionic-team/capacitor</td>
</tr>
<tr>
<td>Backing</td>
<td>Google</td>
<td>Google + JetBrains</td>
<td>Meta</td>
<td>Microsoft</td>
<td>Ionic (OutSystems)</td>
</tr>
</tbody>
</table>
<p>All five are alive. Flutter’s fast cadence is why we pin the SDK version.</p>
<h2 id="9-team-factor">9. Team factor</h2>
<ul>
<li><strong>No one in the team has ever developed for mobile.</strong> This is the main fact behind this decision. Whatever we pick, the mobile owner learns a new field during the MVP.</li>
<li><strong>Flutter is the simplest entry point for us:</strong>
<ul>
<li>one codebase and one language for the whole app, with no Gradle or Android lifecycle to learn on day one;</li>
<li>a simple model: everything is a widget, composed like components in the web client;</li>
<li><strong>hot reload</strong> shows a change in about a second without losing the app state, which makes learning by trying fast;</li>
<li><strong>Dart is close to C# and Java</strong> (classes, generics, <code>async</code>/<code>await</code>, null safety), so the server owner, who knows C#, can review mobile code.</li>
</ul>
</li>
<li>With <strong>Kotlin + Compose</strong>, the mobile owner would learn Kotlin, Gradle and Android at the same time.</li>
<li>With <strong>React Native</strong>, they would also learn React, which nobody in the team uses (the web client is Svelte).</li>
<li>With <strong>.NET MAUI</strong>, the language matches the server owner, but the mobile owner would still learn XAML, MVVM and MAUI’s platform specifics, and MAUI’s community is the smallest.</li>
<li>Everyone already knows SQL and HTTP, so the data side of the app (calling the API, showing lists) is familiar in every option.</li>
</ul>
<h2 id="10-decision">10. Decision</h2>
<p><strong>Flutter.</strong> It is the fastest path for a team with no mobile experience to a secure (PKCE + Keystore through mature packages), accessible (semantics tree, guideline tests in CI) Android app. One codebase, hot reload and a language close to C# reduce the risk of the mobile client falling behind the web client, which would lower our feature count. Its packages for our exact tasks all score at least 140/160 on pub.dev and were updated in 2026.</p>
<p><strong>Fallback: Kotlin + Jetpack Compose.</strong> It is technically stronger (best TalkBack support, smallest app) and would be our choice with an experienced Android developer. We switch if the M1 spike shows that TalkBack cannot read our Flutter screens correctly, or that the <code>.apk</code> cannot be built reliably.</p>
<h2 id="11-risks-and-mitigations">11. Risks and mitigations</h2>
<table>
<thead>
<tr>
<th>Risk</th>
<th>Mitigation</th>
</tr>
</thead>
<tbody>
<tr>
<td>Custom widgets are silent for TalkBack (Flutter draws its own UI)</td>
<td>Use Material widgets first; <code>Semantics</code> on custom ones; guideline tests in CI; TalkBack check in M1 on a real phone</td>
</tr>
<tr>
<td>Building the <code>.apk</code> in Docker fails or is slow (large image)</td>
<td>Prove it in week 1–2 (M5); cache the image; roadmap fallback: build outside Docker for the MVP and document it</td>
</tr>
<tr>
<td>Dart is new to the team</td>
<td>Official codelabs; server owner reviews (C#-like syntax); keep state management simple</td>
</tr>
<tr>
<td>OAuth redirect back to the app is mis-configured (SEC-AUTH)</td>
<td><code>flutter_appauth</code> with PKCE and a custom scheme; test with GitHub login early (M3)</td>
</tr>
<tr>
<td>Fast Flutter releases break the build</td>
<td>Pin the Flutter version in the Dockerfile; upgrade deliberately</td>
</tr>
<tr>
<td>Mobile offers fewer services than web (feature count drops)</td>
<td>Mobile reads the catalogue from <code>about.json</code>, so new services appear without mobile code</td>
</tr>
</tbody>
</table>
<h2 id="12-sources">12. Sources</h2>
<ul>
<li>SynergyBoat, Flutter vs React Native vs Native 2025 benchmark: <a
  href="https://www.synergyboat.com/blog/flutter-vs-react-native-vs-native-performance-benchmark-2025"
  rel="nofollow"
>https://www.synergyboat.com/blog/flutter-vs-react-native-vs-native-performance-benchmark-2025</a></li>
<li>Stack Overflow Developer Survey 2024 (other frameworks): <a
  href="https://survey.stackoverflow.co/2024/technology"
  rel="nofollow"
>https://survey.stackoverflow.co/2024/technology</a></li>
<li>Stack Overflow Developer Survey 2026 (languages): <a
  href="https://survey.stackoverflow.co/2026/technology/data"
  rel="nofollow"
>https://survey.stackoverflow.co/2026/technology/data</a></li>
<li>Flutter release list (versions, dates, Dart version): <a
  href="https://storage.googleapis.com/flutter_infra_release/releases/releases_linux.json"
  rel="nofollow"
>https://storage.googleapis.com/flutter_infra_release/releases/releases_linux.json</a></li>
<li>Flutter accessibility: <a
  href="https://docs.flutter.dev/ui/accessibility"
  rel="nofollow"
>https://docs.flutter.dev/ui/accessibility</a></li>
<li>Flutter <code>meetsGuideline</code>: <a
  href="https://api.flutter.dev/flutter/flutter_test/meetsGuideline.html"
  rel="nofollow"
>https://api.flutter.dev/flutter/flutter_test/meetsGuideline.html</a></li>
<li>Flutter app size: <a
  href="https://docs.flutter.dev/perf/app-size"
  rel="nofollow"
>https://docs.flutter.dev/perf/app-size</a></li>
<li>Flutter app architecture guide: <a
  href="https://docs.flutter.dev/app-architecture"
  rel="nofollow"
>https://docs.flutter.dev/app-architecture</a></li>
<li>pub.dev packages (versions, points, downloads): <a
  href="https://pub.dev/packages/flutter_appauth"
  rel="nofollow"
>https://pub.dev/packages/flutter_appauth</a>, <a
  href="https://pub.dev/packages/flutter_secure_storage"
  rel="nofollow"
>https://pub.dev/packages/flutter_secure_storage</a>, <a
  href="https://pub.dev/packages/dio"
  rel="nofollow"
>https://pub.dev/packages/dio</a>, <a
  href="https://pub.dev/packages/swagger_parser"
  rel="nofollow"
>https://pub.dev/packages/swagger_parser</a>, <a
  href="https://pub.dev/packages/go_router"
  rel="nofollow"
>https://pub.dev/packages/go_router</a>, <a
  href="https://pub.dev/packages/flutter_riverpod"
  rel="nofollow"
>https://pub.dev/packages/flutter_riverpod</a>, <a
  href="https://pub.dev/packages/intl"
  rel="nofollow"
>https://pub.dev/packages/intl</a>, <a
  href="https://pub.dev/packages/accessibility_tools"
  rel="nofollow"
>https://pub.dev/packages/accessibility_tools</a></li>
<li>Flutter Docker image: <a
  href="https://github.com/cirruslabs/docker-images-flutter"
  rel="nofollow"
>https://github.com/cirruslabs/docker-images-flutter</a></li>
<li>Kotlin releases: <a
  href="https://github.com/JetBrains/kotlin/releases"
  rel="nofollow"
>https://github.com/JetBrains/kotlin/releases</a> ; Compose BOM: <a
  href="https://developer.android.com/develop/ui/compose/bom"
  rel="nofollow"
>https://developer.android.com/develop/ui/compose/bom</a></li>
<li>React Native releases: <a
  href="https://github.com/facebook/react-native/releases"
  rel="nofollow"
>https://github.com/facebook/react-native/releases</a></li>
<li>.NET MAUI releases: <a
  href="https://github.com/dotnet/maui/releases"
  rel="nofollow"
>https://github.com/dotnet/maui/releases</a></li>
<li>Capacitor releases: <a
  href="https://github.com/ionic-team/capacitor/releases"
  rel="nofollow"
>https://github.com/ionic-team/capacitor/releases</a></li>
</ul>
</article>

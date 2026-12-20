# AREA mobile client

Android app of AREA, written with Flutter. It lists the automations of an account, switches them on or off and shows what they did. Automations are built on the web client: the subject keeps building out of the mobile client.

| Document | Content |
| --- | --- |
| This file | Install, develop and build the app |
| [DEMO.md](DEMO.md) | Step-by-step script of the MVP demo |
| [DOC.md](DOC.md) | Progress of the mobile tasks, what remains, known limits |
| [Technical choice](../../documentation/AREA/src/routes/developer/mobile/+page.svelte) | Why Flutter, compared with the alternatives |

## What the app does

| Screen | Actions | API |
| --- | --- | --- |
| Server address | Type the address of the server; it is checked, then saved | `GET /about.json` |
| Register, log in | Email and password (8 to 128 characters) | `POST /auth/register`, `POST /auth/login` |
| Automations | See trigger, state and last run; switch on or off | `GET /areas`, `PATCH /areas/{id}` |
| Executions | Status of each run and of each step, with the error message; **Check now** runs the automation at once | `GET /areas/{id}/runs`, `POST /areas/{id}/runs` |

Every screen has **FR** and **EN** buttons. Until one is tapped, the app follows the language of the phone (French, otherwise English).

The login token is kept in the Android Keystore (`flutter_secure_storage`) and lasts 24 hours. An expired or rejected token logs the user out, and so does changing the server address.

## Install it on a phone

No Flutter or Android SDK is needed: Docker builds the `.apk`. From the repository root:

```bash
cp -n .env.example .env
docker compose --profile mobile up -d --build
```

The first build takes several minutes and downloads a few GB; later ones use the Docker cache.

1. Put the phone on the same network as the computer.
2. On the phone, open `http://<IP of the computer>:8082/` and download `client.apk` (`APK_PORT` in `.env` changes the port).
3. Allow the installation when Android asks.
4. In the app, enter `http://<IP of the computer>:8080`, then create an account.

On the Android emulator the server address is `http://10.0.2.2:8080`.

For a phone only, `docker compose --profile mobile build --build-arg TARGET_PLATFORM=android-arm64 client_mobile` gives a file of about 16 MB instead of about 51 MB. It does not run on the x86_64 emulator.

## Develop

Flutter 3.44.0 and the Android SDK; `flutter doctor` checks the installation. The same version is pinned in `src/mobile/Dockerfile` and in the CI: change the three together.

```bash
cd src/mobile
flutter pub get        # also generates lib/l10n/app_localizations*.dart
flutter run            # phone with USB debugging, or an emulator
```

The app needs a server: `docker compose up -d --build` from the repository root.

The first `flutter build apk --release` downloads Gradle and the Android dependencies into `~/.gradle`, and `flutter pub get` fills `~/.pub-cache`; both are reused afterwards. If the build stops with `Received status code 429 ... Too Many Requests` from `repo.maven.apache.org`, the registry is throttling your network address: wait a minute and run the same command again, what was already downloaded is kept. The CI job retries its release build up to three times for the same reason.

Before a pull request, run what the `mobile` CI job runs:

```bash
dart format --output=none --set-exit-if-changed lib test
flutter analyze
flutter test
```

## Signing key

Android only updates an app when the new `.apk` is signed with the same key. Without your own key, local and Docker builds use different debug keys, and the old app must be uninstalled first. To sign both with one key, create it once:

```bash
cd src/mobile/android
PASS=$(openssl rand -hex 16)
keytool -genkeypair -keystore area-release.jks -alias area -keyalg RSA -keysize 2048 -validity 10000 -storepass "$PASS" -keypass "$PASS" -dname "CN=AREA"
printf 'storeFile=area-release.jks\nstorePassword=%s\nkeyAlias=area\nkeyPassword=%s\n' "$PASS" "$PASS" > key.properties
```

Never commit the two files (both are git-ignored) and keep a copy of them. The Docker build picks them up from `src/mobile/android/`.

## Code

```
lib/
  main.dart, app.dart, router.dart
  data/     api/ (HTTP client, adds the bearer token), auth/, areas/, storage/ (server address, language, token)
  ui/       one folder per screen: view (widgets) and view model (state and logic)
            widgets/ (shared), theme.dart
  l10n/     app_en.arb, app_fr.arb; the app_localizations*.dart files are generated
test/       widget and unit tests
docker/     web page and nginx settings that serve the .apk
```

- The router decides which screen is reachable: no server address leads to the address screen, no session to the login screen.
- All text shown to the user goes through `lib/l10n/*.arb`, in both languages. Server validation errors are rewritten from their `codes`.
- The theme reuses the colours and monospace headings of the web client. It is dark only.
- `android:usesCleartextTraffic` is enabled because the user chooses the server address, often plain `http://` on a local network. A deployed server must use HTTPS.

## Accessibility

`flutter test` checks text contrast, tap target size and control labels on the server address, login, automations and executions screens. These automated checks do not replace a TalkBack pass on a phone. See [DOC.md](DOC.md) for what was checked by hand.

## Troubleshooting

| Symptom | What to do |
| --- | --- |
| The phone cannot open `:8082` or the app cannot reach the server | Check that the stack is up (`docker compose ps`) and that both devices share a network. Some networks and phone hotspots block traffic between devices |
| Android refuses to install the `.apk` | An AREA app signed with another key is installed: uninstall it first |
| Nothing changed after a reinstall | An older downloaded file was opened: delete it, or open `client.apk?v=2` |
| Back on the login screen | The session lasts 24 hours |

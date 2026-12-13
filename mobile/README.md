# AREA mobile client

Flutter app (Android). It lists, enables and monitors workflows; building workflows is web only.
Choice and comparison: [mobile page of the documentation](../documentation/AREA/src/routes/developer/mobile/+page.svelte).

## Status

Server address screen (checks `GET /about.json`, saves the address) and account screens: register and log in with email and password (`POST /auth/register`, `POST /auth/login`). The token is stored in the Android Keystore (`flutter_secure_storage`); an expired or rejected (401) token logs the user out, as does changing the server. Once logged in, the app lists the automations (`GET /areas`), switches them on or off (`PATCH /areas/{id}`) and shows their executions and steps (`GET /areas/{id}/runs`); checks that found nothing new are hidden. Automations are created on the web client.

## Setup

Flutter 3.44.0 (the version used to build and test this app, and the one pinned in `mobile/Dockerfile`) and the Android SDK. Check with `flutter doctor`.

```bash
cd mobile
flutter pub get          # also generates lib/l10n/app_localizations*.dart
flutter analyze
flutter test
dart format .
```

## Run

```bash
flutter run                        # phone with USB debugging, or an emulator
flutter build apk --release        # build/app/outputs/flutter-apk/app-release.apk
```

Start the server so that a phone can reach it:

```bash
cd server
ASPNETCORE_URLS=http://0.0.0.0:8080 dotnet run --project src/Area.Api --no-launch-profile
```

Server address to type in the app: `http://<LAN IP of the PC>:8080` on a real phone, `http://10.0.2.2:8080` on the Android emulator.

## Build the .apk with Docker

From the repository root (no Flutter or Android SDK needed on the machine):

```bash
cp .env.example .env
docker compose --profile mobile up --build
```

`mobile/Dockerfile` pins Flutter (`FLUTTER_VERSION`, 3.44.0), builds `flutter build apk --release` and ships the file in a small nginx image. The app is then at `http://<IP of the machine>:8082/client.apk` (port set by `APK_PORT` in `.env`). The first build takes several minutes (image, Flutter and Gradle downloads); later ones reuse the Docker cache. `mobile/.dockerignore` keeps `build/` and other generated files out of the build context.

The `.apk` is signed with the debug key, which is enough for a school project. Add `--build-arg TARGET_PLATFORM=android-arm64` to `docker compose build` for a phone-only file (about 16 MB instead of 51 MB).

## Signing key

Android only updates an app when the new `.apk` is signed with the same key. Without your own key, local and Docker builds use different debug keys and you have to uninstall first. To sign both with one key, create it once (never commit it, both files are git-ignored):

```
cd mobile/android
PASS=$(openssl rand -hex 16)
keytool -genkeypair -keystore area-release.jks -alias area -keyalg RSA -keysize 2048 -validity 10000 -storepass "$PASS" -keypass "$PASS" -dname "CN=AREA"
printf 'storeFile=area-release.jks\nstorePassword=%s\nkeyAlias=area\nkeyPassword=%s\n' "$PASS" "$PASS" > key.properties
```

Keep a copy of both files: a lost key means uninstalling the app once. The `docker compose` build picks them up from `mobile/android/`.

## Design

Dark theme with the colours and monospace headings of the web client (`lib/ui/theme.dart`). Contrast, labels and tap target sizes are checked by the widget tests.

## Demo

Step-by-step script of the MVP demo: [DEMO.md](DEMO.md).

## Layout

```
lib/
  main.dart, app.dart, router.dart
  ui/      one folder per screen: view (widgets) + view model (state and logic)
  data/    api/ (HTTP client, adds the bearer token), auth/ (register and login calls), areas/ (automations and runs) and storage/ (server address, session token)
  l10n/    app_en.arb, app_fr.arb (texts); app_localizations*.dart are generated
test/      widget and unit tests, including accessibility guideline checks
```

All user-facing text goes through `lib/l10n/*.arb` (English and French). `android:usesCleartextTraffic` is enabled because the server address is chosen by the user and is often plain `http://` on a local network.

# AREA mobile client

Flutter app (Android). It lists, enables and monitors workflows; building workflows is web only.
Choice and comparison: [mobile page of the documentation](../documentation/AREA/src/routes/developer/mobile/+page.svelte).

## Status

Skeleton: server address screen (checks `GET /about.json`, saves the address). Login, automations list and executions come next.

## Setup

Flutter 3.44.0 (the version used to build and test this app; pinning it in Docker is part of M5) and the Android SDK. Check with `flutter doctor`.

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

## Layout

```
lib/
  main.dart, app.dart, router.dart
  ui/      one folder per screen: view (widgets) + view model (state and logic)
  data/    api/ (HTTP, talks to the server) and storage/ (settings on the phone)
  l10n/    app_en.arb, app_fr.arb (texts); app_localizations*.dart are generated
test/      widget and unit tests, including accessibility guideline checks
```

All user-facing text goes through `lib/l10n/*.arb` (English and French). `android:usesCleartextTraffic` is enabled because the server address is chosen by the user and is often plain `http://` on a local network.

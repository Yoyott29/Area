# Image of the Android client (src/mobile/), built by docker-compose.yml (service client_mobile,
# profile "mobile"). Stage 1 builds the release .apk with a pinned Flutter; stage 2 is a small
# web server that serves it, so a phone on the same network downloads it with its browser.
#
# The Flutter version is pinned on purpose: the image tag "stable" moves, and a newer Flutter
# can break the build. Bump it deliberately, together with the version in src/mobile/README.md.
ARG FLUTTER_VERSION=3.44.0

FROM ghcr.io/cirruslabs/flutter:${FLUTTER_VERSION} AS build
WORKDIR /app

# Dependencies first: this layer stays cached until pubspec.yaml or pubspec.lock changes.
# l10n.yaml and the .arb files come along because "flutter pub get" generates the localizations.
COPY pubspec.yaml pubspec.lock l10n.yaml ./
COPY lib/l10n lib/l10n
RUN flutter pub get

COPY . .

# All CPU architectures by default (phones and the x86_64 emulator, about 51 MB). For a phone
# only, add --build-arg TARGET_PLATFORM=android-arm64 (about 16 MB, faster to download).
# Signed with android/key.properties when it exists (see README.md), else with a debug key
# that changes when the image is rebuilt from scratch. The key stays in this build stage.
ARG TARGET_PLATFORM=android-arm,android-arm64,android-x64
RUN flutter build apk --release --target-platform ${TARGET_PLATFORM} \
    && cp build/app/outputs/flutter-apk/app-release.apk /client.apk

FROM nginx:1.27-alpine
COPY docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY docker/index.html /usr/share/nginx/html/index.html
COPY --from=build /client.apk /usr/share/nginx/html/client.apk
EXPOSE 80

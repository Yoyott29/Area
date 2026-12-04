FROM ghcr.io/cirruslabs/flutter:stable AS build
WORKDIR /app
# Generate the android/ scaffolding (not committed), then overlay our sources.
RUN flutter create --project-name area_demo --org eu.area --platforms android -e /app/gen \
    && mv /app/gen/android /app/android
COPY pubspec.yaml .
RUN flutter pub get
COPY lib ./lib
# Allow http:// (cleartext) + internet permission for the demo
RUN sed -i 's#<application#<uses-permission android:name="android.permission.INTERNET"/>\n    <application android:usesCleartextTraffic="true"#' android/app/src/main/AndroidManifest.xml
RUN flutter build apk --debug

FROM alpine:3.20
COPY --from=build /app/build/app/outputs/flutter-apk/app-debug.apk /client.apk
# Copy the APK into the shared volume (/shared), then exit
CMD ["sh", "-c", "cp /client.apk /shared/client.apk && echo 'client.apk ready'"]

import 'package:flutter/material.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'app.dart';
import 'data/api/api_client.dart';
import 'data/api/server_probe.dart';
import 'data/areas/area_repository.dart';
import 'data/auth/auth_repository.dart';
import 'data/storage/session_store.dart';
import 'data/storage/settings_store.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  final settings = SettingsStore(await SharedPreferences.getInstance());
  final session = SessionStore(SecureSessionStorage());
  await session.load();
  final api = createApiClient(settings, session);
  runApp(AreaApp(
    settings: settings,
    session: session,
    probe: HttpServerProbe(),
    auth: HttpAuthRepository(api),
    areas: HttpAreaRepository(api),
  ));
}

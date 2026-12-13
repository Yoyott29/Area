import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:go_router/go_router.dart';

import 'data/api/server_probe.dart';
import 'data/areas/area_repository.dart';
import 'data/auth/auth_repository.dart';
import 'data/storage/session_store.dart';
import 'data/storage/settings_store.dart';
import 'l10n/app_localizations.dart';
import 'router.dart';

class AreaApp extends StatefulWidget {
  const AreaApp({
    super.key,
    required this.settings,
    required this.session,
    required this.probe,
    required this.auth,
    required this.areas,
  });

  final SettingsStore settings;
  final SessionStore session;
  final ServerProbe probe;
  final AuthRepository auth;
  final AreaRepository areas;

  @override
  State<AreaApp> createState() => _AreaAppState();
}

class _AreaAppState extends State<AreaApp> {
  late final GoRouter _router = buildRouter(
    settings: widget.settings,
    session: widget.session,
    probe: widget.probe,
    auth: widget.auth,
    areas: widget.areas,
  );

  @override
  void dispose() {
    _router.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp.router(
      onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
      routerConfig: _router,
      localizationsDelegates: const [
        AppLocalizations.delegate,
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      supportedLocales: AppLocalizations.supportedLocales,
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: Colors.indigo),
        useMaterial3: true,
      ),
    );
  }
}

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
import 'ui/theme.dart';
import 'ui/widgets/language_switcher.dart';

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
    return SettingsScope(
      settings: widget.settings,
      child: ListenableBuilder(
        listenable: widget.settings,
        builder: (context, _) => MaterialApp.router(
          onGenerateTitle: (context) => AppLocalizations.of(context).appTitle,
          routerConfig: _router,
          locale: switch (widget.settings.language) {
            final code? => Locale(code),
            null => null,
          },
          localizationsDelegates: const [
            AppLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            GlobalWidgetsLocalizations.delegate,
            GlobalCupertinoLocalizations.delegate,
          ],
          supportedLocales: AppLocalizations.supportedLocales,
          // Dark only, like the web client.
          theme: buildAreaTheme(),
        ),
      ),
    );
  }
}

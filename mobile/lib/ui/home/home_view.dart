import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/storage/session_store.dart';
import '../../data/storage/settings_store.dart';
import '../../l10n/app_localizations.dart';

/// Placeholder: replaced by the automations list (M4).
class HomeView extends StatelessWidget {
  const HomeView({super.key, required this.settings, required this.session});

  final SettingsStore settings;
  final SessionStore session;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.homeTitle),
        actions: [
          IconButton(
            tooltip: l10n.logout,
            icon: const Icon(Icons.logout),
            // The router sends the user back to the login screen.
            onPressed: session.clear,
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(l10n.homeConnectedTo(settings.serverUrl ?? '')),
          const SizedBox(height: 8),
          Text(l10n.homeComingSoon),
          const SizedBox(height: 16),
          OutlinedButton(
            onPressed: () => context.go('/server'),
            child: Text(l10n.changeServer),
          ),
        ],
      ),
    );
  }
}

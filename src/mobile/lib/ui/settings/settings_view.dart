import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/storage/session_store.dart';
import '../../data/storage/settings_store.dart';
import '../../l10n/app_localizations.dart';
import '../theme.dart';
import '../widgets/language_switcher.dart';
import '../widgets/top_menu.dart';
import 'settings_view_model.dart';

/// Server address, language, signed-in account and sign out.
class SettingsView extends StatefulWidget {
  const SettingsView({
    super.key,
    required this.settings,
    required this.session,
    required this.viewModel,
  });

  final SettingsStore settings;
  final SessionStore session;
  final SettingsViewModel viewModel;

  @override
  State<SettingsView> createState() => _SettingsViewState();
}

class _SettingsViewState extends State<SettingsView> {
  /// Kept here: the router may rebuild this screen with a new view model.
  late final SettingsViewModel vm = widget.viewModel;

  @override
  void initState() {
    super.initState();
    vm.load();
  }

  @override
  void dispose() {
    vm.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: const TopBar(current: AppPage.settings),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          _SectionTitle(l10n.serverAddressTitle),
          Text(l10n.homeConnectedTo(widget.settings.serverUrl ?? '')),
          const SizedBox(height: 12),
          OutlinedButton(
            // The address form is the one of the first launch.
            onPressed: () => context.go('/server'),
            child: Text(l10n.changeServer),
          ),
          const SizedBox(height: 24),
          _SectionTitle(l10n.languageLabel),
          const LanguageSwitcher(),
          const SizedBox(height: 24),
          _SectionTitle(l10n.emailLabel),
          ListenableBuilder(
            listenable: vm,
            builder: (context, _) => Text(
              vm.loading
                  ? l10n.pleaseWait
                  : vm.email ?? l10n.accountEmailUnavailable,
            ),
          ),
          const SizedBox(height: 24),
          OutlinedButton(
            // The router sends the user back to the login screen.
            onPressed: widget.session.clear,
            child: Text(l10n.logout),
          ),
        ],
      ),
    );
  }
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);

  final String text;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: Semantics(
        header: true,
        child: Text(
          text,
          style: const TextStyle(
            color: AreaColors.heading,
            fontFamily: displayFont,
            fontSize: 17,
            fontWeight: FontWeight.w700,
          ),
        ),
      ),
    );
  }
}

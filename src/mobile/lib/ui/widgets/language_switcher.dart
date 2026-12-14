import 'package:flutter/material.dart';

import '../../data/storage/settings_store.dart';
import '../../l10n/app_localizations.dart';

/// Gives [LanguageSwitcher] the settings without passing them through every view.
class SettingsScope extends InheritedWidget {
  const SettingsScope({
    super.key,
    required this.settings,
    required super.child,
  });

  final SettingsStore settings;

  static SettingsStore of(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<SettingsScope>()!.settings;

  @override
  bool updateShouldNotify(SettingsScope oldWidget) =>
      settings != oldWidget.settings;
}

/// The FR / EN buttons of the web header. Until one is tapped, the app follows
/// the language of the phone.
class LanguageSwitcher extends StatelessWidget {
  const LanguageSwitcher({super.key});

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Semantics(
        container: true,
        label: AppLocalizations.of(context).languageLabel,
        child: SegmentedButton<String>(
          // Each language is named in its own language, whatever the app shows.
          segments: const [
            ButtonSegment(
              value: 'fr',
              label: Text('FR', semanticsLabel: 'Français'),
            ),
            ButtonSegment(
              value: 'en',
              label: Text('EN', semanticsLabel: 'English'),
            ),
          ],
          selected: {Localizations.localeOf(context).languageCode},
          onSelectionChanged: (selection) =>
              SettingsScope.of(context).saveLanguage(selection.single),
        ),
      ),
    );
  }
}

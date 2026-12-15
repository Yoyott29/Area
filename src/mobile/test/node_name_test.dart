import 'package:area_mobile/l10n/app_localizations.dart';
import 'package:area_mobile/ui/widgets/status.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

/// The node types the server registers, one connector type per entry.
const registeredNodeTypes = [
  'github.new_issue',
  'github.comment_issue',
  'gmail.new_message',
  'gmail.send_email',
  'timer.every_x_minutes',
  'discord.send_webhook_message',
  'ntfy.send_notification',
];

void main() {
  for (final language in ['en', 'fr']) {
    test('every registered node type has a label in $language', () {
      final l10n = lookupAppLocalizations(Locale(language));
      for (final type in registeredNodeTypes) {
        final label = nodeName(l10n, type);
        expect(label, isNot(type), reason: '$type is shown as its raw id');
        expect(label, isNotEmpty);
      }
    });
  }

  test('an unknown node type is shown as is', () {
    final l10n = lookupAppLocalizations(const Locale('en'));
    expect(nodeName(l10n, 'slack.post'), 'slack.post');
  });
}

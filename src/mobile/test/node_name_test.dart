import 'package:area_mobile/l10n/app_localizations.dart';
import 'package:area_mobile/ui/widgets/status.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

/// The node types the server registers, so the ones `GET /about.json` publishes.
const registeredNodeTypes = [
  'github.new_issue',
  'github.new_pull_request',
  'github.comment_issue',
  'gmail.new_message',
  'gmail.send_email',
  'timer.every_x_minutes',
  'timer.every_day_at',
  'discord.send_webhook_message',
  'discord.send_embed_message',
  'ntfy.send_notification',
  'ntfy.send_priority_notification',
  'notion.new_page',
  'notion.create_page',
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
      // Two nodes with the same name could not be told apart.
      final labels = {for (final t in registeredNodeTypes) nodeName(l10n, t)};
      expect(labels, hasLength(registeredNodeTypes.length));
    });
  }

  test('an unknown node type is shown as is', () {
    final l10n = lookupAppLocalizations(const Locale('en'));
    expect(nodeName(l10n, 'slack.post'), 'slack.post');
  });
}

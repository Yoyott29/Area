import 'package:flutter/material.dart';

import '../../l10n/app_localizations.dart';
import '../theme.dart';

/// Status is given by an icon and a word, never by colour alone.
(IconData, String, Color) runStatus(AppLocalizations l10n, String status) =>
    switch (status) {
      'succeeded' => (
          Icons.check_circle_outline,
          l10n.statusSucceeded,
          AreaColors.success
        ),
      'failed' || 'dead_letter' => (
          Icons.error_outline,
          l10n.statusFailed,
          AreaColors.error
        ),
      'queued' => (Icons.schedule, l10n.statusQueued, AreaColors.muted),
      'running' => (Icons.autorenew, l10n.statusRunning, AreaColors.accentSoft),
      'waiting_retry' => (
          Icons.update,
          l10n.statusRetry,
          AreaColors.accentSoft
        ),
      _ => (Icons.help_outline, status, AreaColors.muted),
    };

/// What a node does, in words. An unknown type is shown as is.
String nodeName(AppLocalizations l10n, String nodeType) => switch (nodeType) {
      'github.new_issue' => l10n.stepNewIssue,
      'timer.every_x_minutes' => l10n.stepTimer,
      'core.condition' => l10n.stepCondition,
      'discord.send_webhook_message' => l10n.stepDiscord,
      'ntfy.send_notification' => l10n.stepNtfy,
      'gmail.new_message' => l10n.stepNewMessage,
      'gmail.send_email' => l10n.stepSendEmail,
      'github.comment_issue' => l10n.stepCommentIssue,
      'github.new_pull_request' => l10n.stepNewPullRequest,
      'timer.every_day_at' => l10n.stepDailyTimer,
      'discord.send_embed_message' => l10n.stepDiscordEmbed,
      'ntfy.send_priority_notification' => l10n.stepNtfyPriority,
      'notion.new_page' => l10n.stepNewNotionPage,
      'notion.create_page' => l10n.stepCreateNotionPage,
      _ => nodeType,
    };

/// Rounded, outlined label, as the web client shows statuses.
class StatusPill extends StatelessWidget {
  const StatusPill({
    super.key,
    required this.icon,
    required this.label,
    required this.color,
  });

  final IconData icon;
  final String label;
  final Color color;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        border: Border.all(color: color.withValues(alpha: 0.6)),
        borderRadius: BorderRadius.circular(999),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 16, color: color),
          const SizedBox(width: 6),
          Flexible(
            child: Text(label, style: TextStyle(color: color, fontSize: 13)),
          ),
        ],
      ),
    );
  }
}

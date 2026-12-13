import 'package:flutter/material.dart';

import '../../data/areas/area_repository.dart';
import '../../l10n/app_localizations.dart';
import 'load_body.dart';
import 'runs_view_model.dart';

/// The executions of one automation, each opening on its steps.
class RunsView extends StatefulWidget {
  const RunsView({super.key, required this.viewModel, required this.title});

  final RunsViewModel viewModel;
  final String title;

  @override
  State<RunsView> createState() => _RunsViewState();
}

class _RunsViewState extends State<RunsView> {
  /// Kept here: the router may rebuild this screen with a new view model.
  late final RunsViewModel vm = widget.viewModel;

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
      appBar: AppBar(
        title: Text(widget.title),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: vm.load,
          ),
        ],
      ),
      body: ListenableBuilder(
        listenable: vm,
        builder: (context, _) => LoadBody<Run>(
          viewModel: vm,
          children: (runs) => [
            if (runs.isEmpty) Text(l10n.runsEmpty),
            for (final run in runs) _RunCard(run),
            if (vm.hiddenChecks > 0) ...[
              const SizedBox(height: 8),
              Text(l10n.runsHiddenChecks(vm.hiddenChecks)),
            ],
          ],
        ),
      ),
    );
  }
}

/// Status is given by an icon and a word, never by colour alone.
(IconData, String) _status(AppLocalizations l10n, String status) =>
    switch (status) {
      'succeeded' => (Icons.check_circle_outline, l10n.statusSucceeded),
      'failed' => (Icons.error_outline, l10n.statusFailed),
      'queued' => (Icons.schedule, l10n.statusQueued),
      'running' => (Icons.autorenew, l10n.statusRunning),
      'waiting_retry' => (Icons.update, l10n.statusRetry),
      _ => (Icons.help_outline, status),
    };

String _stepName(AppLocalizations l10n, String nodeType) => switch (nodeType) {
      'github.new_issue' => l10n.stepNewIssue,
      'core.condition' => l10n.stepCondition,
      'discord.send_webhook_message' => l10n.stepDiscord,
      'ntfy.send_notification' => l10n.stepNtfy,
      _ => nodeType,
    };

class _RunCard extends StatelessWidget {
  const _RunCard(this.run);

  final Run run;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final material = MaterialLocalizations.of(context);
    final date = run.createdAt.toLocal();
    final when = '${material.formatShortDate(date)} '
        '${material.formatTimeOfDay(TimeOfDay.fromDateTime(date))}';
    final (icon, label) = _status(l10n, run.displayedStatus);
    return Card(
      child: ExpansionTile(
        leading: Icon(icon),
        title: Text(label),
        subtitle: Text(when),
        children: [
          for (final step in run.steps)
            ListTile(
              leading: Icon(_status(l10n, step.status).$1),
              title: Text(_stepName(l10n, step.nodeType)),
              subtitle: Text([
                _status(l10n, step.status).$2,
                if (step.errorMessage != null) step.errorMessage!,
              ].join('\n')),
            ),
        ],
      ),
    );
  }
}

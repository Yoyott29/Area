import 'package:flutter/material.dart';

import '../../data/areas/area_repository.dart';
import '../../l10n/app_localizations.dart';
import '../theme.dart';
import '../widgets/language_switcher.dart';
import '../widgets/status.dart';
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
            const LanguageSwitcher(),
            const SizedBox(height: 12),
            _CheckNow(vm),
            if (runs.isEmpty) Text(l10n.runsEmpty),
            for (final run in runs) _RunCard(run),
          ],
        ),
      ),
    );
  }
}

/// Button running the automation at once, and what came out of it.
class _CheckNow extends StatelessWidget {
  const _CheckNow(this.vm);

  final RunsViewModel vm;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final failure = vm.checkFailure;
    final message = vm.checking
        ? l10n.checkingNow
        : failure != null
            ? areaFailureText(l10n, failure)
            : switch (vm.checkResult) {
                null => null,
                CheckResult.done => l10n.checkDone,
                CheckResult.nothingNew => l10n.checkNothingNew,
                CheckResult.failed => l10n.checkFailed,
                CheckResult.stillRunning => l10n.checkStillRunning,
              };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        FilledButton.icon(
          onPressed: vm.checking ? null : vm.checkNow,
          icon: const Icon(Icons.play_arrow),
          label: Semantics(
            label: l10n.checkNowAction,
            excludeSemantics: true,
            child: Text(l10n.checkNow),
          ),
        ),
        if (vm.checking) const LinearProgressIndicator(),
        if (message != null)
          Padding(
            padding: const EdgeInsets.symmetric(vertical: 8),
            child: Semantics(liveRegion: true, child: Text(message)),
          ),
        const SizedBox(height: 12),
      ],
    );
  }
}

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
    final (icon, label, color) = runStatus(l10n, run.displayedStatus);
    // One spoken label for the whole entry, which is the tap target that
    // opens its steps: status, date and number of steps.
    final spoken = [
      l10n.runEntryLabel(label, when, run.steps.length),
      if (run.isEmptyCheck) l10n.noNewEvent,
    ].join(', ');
    return Card(
      child: ExpansionTile(
        title: Semantics(
          label: spoken,
          excludeSemantics: true,
          child: Align(
            alignment: AlignmentDirectional.centerStart,
            child: StatusPill(icon: icon, label: label, color: color),
          ),
        ),
        subtitle: ExcludeSemantics(
          child: Padding(
            padding: const EdgeInsets.only(top: 6),
            child: Text(
              run.isEmptyCheck ? '$when\n${l10n.noNewEvent}' : when,
              style: const TextStyle(color: AreaColors.muted),
            ),
          ),
        ),
        children: [
          const Divider(height: 1),
          for (final step in run.steps) _StepTile(step),
        ],
      ),
    );
  }
}

class _StepTile extends StatelessWidget {
  const _StepTile(this.step);

  final RunStep step;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final (icon, label, color) = runStatus(l10n, step.status);
    return MergeSemantics(
      child: ListTile(
        leading: Icon(icon, color: color),
        title: Text(nodeName(l10n, step.nodeType)),
        subtitle: Text([
          label,
          if (step.errorMessage != null) step.errorMessage!,
        ].join('\n')),
      ),
    );
  }
}

import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/areas/area_repository.dart';
import '../../l10n/app_localizations.dart';
import '../areas/load_body.dart';
import '../theme.dart';
import '../widgets/status.dart';
import 'enabled_pill.dart';
import 'workflow_view_model.dart';

/// What one automation does, read only: workflows are written on the web client.
class WorkflowView extends StatefulWidget {
  const WorkflowView({super.key, required this.viewModel, required this.title});

  final WorkflowViewModel viewModel;

  /// Shown until the automation is loaded.
  final String title;

  @override
  State<WorkflowView> createState() => _WorkflowViewState();
}

class _WorkflowViewState extends State<WorkflowView> {
  /// Kept here: the router may rebuild this screen with a new view model.
  late final WorkflowViewModel vm = widget.viewModel;

  String get _name => vm.detail?.name ?? widget.title;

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

  void _openRuns() {
    context.push(Uri(
      path: '/areas/${vm.areaId}',
      queryParameters: {'name': _name},
    ).toString());
  }

  /// Hook for the run details screen, which does not exist yet: it will open
  /// [runId]. Until then the executions are opened, where that run is listed.
  void _openRunDetails(String runId) => _openRuns();

  Future<void> _runNow() async {
    final runId = await vm.runNow();
    if (!mounted) return;
    if (runId != null) {
      _openRunDetails(runId);
      return;
    }
    final failure = vm.runFailure;
    if (failure == null) return;
    final l10n = AppLocalizations.of(context);
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(areaFailureText(l10n, failure))),
    );
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return ListenableBuilder(
      listenable: vm,
      builder: (context, _) => Scaffold(
        appBar: AppBar(
          title: Text(_name),
          actions: [
            IconButton(
              tooltip: l10n.refresh,
              icon: const Icon(Icons.refresh),
              onPressed: vm.load,
            ),
          ],
        ),
        body: LoadBody<AreaDetail>(
          viewModel: vm,
          children: (areas) => [
            for (final area in areas) ...[
              Align(
                alignment: AlignmentDirectional.centerStart,
                child: EnabledPill(enabled: area.enabled),
              ),
              const SizedBox(height: 12),
              FilledButton.icon(
                onPressed: vm.starting ? null : _runNow,
                icon: const Icon(Icons.play_arrow),
                label: Text(l10n.runNow),
              ),
              const SizedBox(height: 8),
              OutlinedButton(
                onPressed: _openRuns,
                child: Text(l10n.workflowRuns),
              ),
              const SizedBox(height: 20),
              ..._definition(l10n, area),
            ],
          ],
        ),
      ),
    );
  }

  /// The nodes, in the order the server runs them.
  List<Widget> _definition(AppLocalizations l10n, AreaDetail area) {
    final condition = area.condition;
    return [
      _Section(
        title: l10n.workflowTrigger,
        lines: [nodeName(l10n, area.triggerType)],
      ),
      if (area.steps.isNotEmpty)
        _Section(title: l10n.workflowAlways, lines: _names(l10n, area.steps)),
      if (condition != null) ...[
        _Section(
          title: nodeName(l10n, 'core.condition'),
          lines: [conditionText(l10n, condition)],
        ),
        _Section(
          title: l10n.workflowThen,
          lines: _names(l10n, area.thenActions),
        ),
        _Section(
          title: l10n.workflowElse,
          lines: _names(l10n, area.elseActions),
        ),
      ],
    ];
  }

  List<String> _names(AppLocalizations l10n, List<String> nodeTypes) =>
      [for (final type in nodeTypes) nodeName(l10n, type)];
}

final _braces = RegExp(r'\{\{\s*|\s*\}\}');

/// The condition as a sentence. An unknown comparison is shown as is.
String conditionText(AppLocalizations l10n, AreaCondition condition) {
  final comparison = switch (condition.comparison) {
    'equals' => l10n.operatorEquals,
    'not_equals' => l10n.operatorNotEquals,
    'contains' => l10n.operatorContains,
    'not_contains' => l10n.operatorNotContains,
    'starts_with' => l10n.operatorStartsWith,
    'ends_with' => l10n.operatorEndsWith,
    'greater_than' => l10n.operatorGreaterThan,
    'less_than' => l10n.operatorLessThan,
    'is_empty' => l10n.operatorIsEmpty,
    'is_not_empty' => l10n.operatorIsNotEmpty,
    final other => other,
  };
  return [
    // The server writes the reference between double braces.
    condition.left.replaceAll(_braces, ''),
    comparison,
    if (condition.right != null) condition.right!,
  ].join(' ');
}

/// One part of the workflow: its title, then its nodes from first to last.
class _Section extends StatelessWidget {
  const _Section({required this.title, required this.lines});

  final String title;
  final List<String> lines;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          // As wide as the screen, whatever the length of the names.
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Semantics(
              header: true,
              child: Text(
                title,
                style: const TextStyle(
                  color: AreaColors.heading,
                  fontFamily: displayFont,
                  fontSize: 17,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
            if (lines.isEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(
                  l10n.workflowNoAction,
                  style: const TextStyle(color: AreaColors.muted),
                ),
              ),
            for (final line in lines)
              Padding(
                padding: const EdgeInsets.only(top: 8),
                child: Text(line),
              ),
          ],
        ),
      ),
    );
  }
}

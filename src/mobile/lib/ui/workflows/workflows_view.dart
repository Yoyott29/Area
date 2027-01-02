import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/areas/area_repository.dart';
import '../../l10n/app_localizations.dart';
import '../areas/load_body.dart';
import '../theme.dart';
import '../widgets/status.dart';
import '../widgets/top_menu.dart';
import 'enabled_pill.dart';
import 'workflow_filter.dart';
import 'workflows_view_model.dart';

/// The user's automations: find one, switch it on or off, open it.
class WorkflowsView extends StatefulWidget {
  const WorkflowsView({super.key, required this.viewModel});

  final WorkflowsViewModel viewModel;

  @override
  State<WorkflowsView> createState() => _WorkflowsViewState();
}

class _WorkflowsViewState extends State<WorkflowsView> {
  /// Kept here: the router may rebuild this screen with a new view model.
  late final WorkflowsViewModel vm = widget.viewModel;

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

  Future<void> _toggle(AreaSummary area, bool enabled) async {
    final messenger = ScaffoldMessenger.of(context);
    final l10n = AppLocalizations.of(context);
    final failure = await vm.setEnabled(area, enabled);
    if (failure != null) {
      messenger.showSnackBar(SnackBar(
        content: Text('${l10n.toggleFailed(area.name)} '
            '${areaFailureText(l10n, failure)}'),
      ));
    }
  }

  /// Opens the automation, then reloads: the last status may have changed.
  Future<void> _open(AreaSummary area) async {
    await context.push(Uri(
      path: '/workflows/${area.id}',
      queryParameters: {'name': area.name},
    ).toString());
    if (mounted) await vm.load();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: TopBar(
        current: AppPage.workflows,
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
        builder: (context, _) => LoadBody<AreaSummary>(
          viewModel: vm,
          children: (areas) => areas.isEmpty
              ? [_Empty(l10n.areasEmpty)]
              : _list(l10n, vm.visible),
        ),
      ),
    );
  }

  List<Widget> _list(AppLocalizations l10n, List<AreaSummary> visible) => [
        // The key keeps the typed text when the loading bar comes and goes.
        _SearchField(
          key: const ValueKey('workflow-search'),
          onChanged: vm.search,
        ),
        const SizedBox(height: 8),
        _StateFilter(selected: vm.state, onSelected: vm.show),
        const SizedBox(height: 12),
        if (visible.isEmpty)
          Semantics(
            liveRegion: true,
            child: Text(l10n.workflowsNoMatch, textAlign: TextAlign.center),
          ),
        for (final area in visible)
          _AreaCard(
            key: ValueKey(area.id),
            area: area,
            onOpen: () => _open(area),
            onToggle: vm.saving.contains(area.id)
                ? null
                : (value) => _toggle(area, value),
          ),
      ];
}

class _Empty extends StatelessWidget {
  const _Empty(this.message);

  final String message;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          children: [
            const Icon(Icons.bolt, size: 40, color: AreaColors.accent),
            const SizedBox(height: 12),
            Text(message, textAlign: TextAlign.center),
          ],
        ),
      ),
    );
  }
}

/// Stays alive when scrolled away, so the text always says what is searched.
class _SearchField extends StatefulWidget {
  const _SearchField({super.key, required this.onChanged});

  final ValueChanged<String> onChanged;

  @override
  State<_SearchField> createState() => _SearchFieldState();
}

class _SearchFieldState extends State<_SearchField>
    with AutomaticKeepAliveClientMixin {
  @override
  bool get wantKeepAlive => true;

  @override
  Widget build(BuildContext context) {
    super.build(context);
    return TextField(
      onChanged: widget.onChanged,
      textInputAction: TextInputAction.search,
      decoration: InputDecoration(
        labelText: AppLocalizations.of(context).workflowsSearch,
        prefixIcon: const Icon(Icons.search),
      ),
    );
  }
}

class _StateFilter extends StatelessWidget {
  const _StateFilter({required this.selected, required this.onSelected});

  final WorkflowState selected;
  final ValueChanged<WorkflowState> onSelected;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Wrap(
      spacing: 8,
      children: [
        for (final state in WorkflowState.values)
          ChoiceChip(
            label: Text(switch (state) {
              WorkflowState.all => l10n.filterAll,
              WorkflowState.active => l10n.filterActive,
              WorkflowState.paused => l10n.filterPaused,
              WorkflowState.failing => l10n.filterFailing,
            }),
            selected: state == selected,
            onSelected: (_) => onSelected(state),
          ),
      ],
    );
  }
}

/// One automation: name, trigger, state, last run and its switch.
class _AreaCard extends StatelessWidget {
  const _AreaCard({
    super.key,
    required this.area,
    required this.onOpen,
    required this.onToggle,
  });

  final AreaSummary area;
  final VoidCallback onOpen;
  final ValueChanged<bool>? onToggle;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final last = area.lastRunStatus;
    // The tile is announced as one thing, in the order it is drawn.
    final spoken = [
      area.name,
      nodeName(l10n, area.triggerType),
      area.enabled ? l10n.areaOn : l10n.areaOff,
      if (last != null) l10n.lastRun(runStatus(l10n, last).$2),
    ].join(', ');
    return Card(
      child: Row(
        children: [
          Expanded(
            child: Semantics(
              container: true,
              button: true,
              label: spoken,
              excludeSemantics: true,
              // Excluding the children also drops the InkWell's tap action.
              onTap: onOpen,
              child: InkWell(
                onTap: onOpen,
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        area.name,
                        style: const TextStyle(
                          color: AreaColors.heading,
                          fontFamily: displayFont,
                          fontSize: 17,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        nodeName(l10n, area.triggerType),
                        style: const TextStyle(color: AreaColors.muted),
                      ),
                      const SizedBox(height: 10),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          EnabledPill(enabled: area.enabled),
                          if (last != null) _lastRun(l10n, last),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
          Semantics(
            container: true,
            label: l10n.toggleArea(area.name),
            child: Switch(value: area.enabled, onChanged: onToggle),
          ),
          const SizedBox(width: 12),
        ],
      ),
    );
  }

  Widget _lastRun(AppLocalizations l10n, String status) {
    final (icon, label, color) = runStatus(l10n, status);
    return StatusPill(icon: icon, label: l10n.lastRun(label), color: color);
  }
}

import '../../data/areas/area_repository.dart';

/// What the list of automations can be narrowed to.
enum WorkflowState {
  all,
  active,
  paused,
  failing;

  bool matches(AreaSummary area) => switch (this) {
        WorkflowState.all => true,
        WorkflowState.active => area.enabled,
        WorkflowState.paused => !area.enabled,
        // The last run ended badly, whether the automation is on or off.
        WorkflowState.failing => area.lastRunStatus == 'failed' ||
            area.lastRunStatus == 'dead_letter',
      };
}

/// The automations whose name contains [query], whatever its case, and that are
/// in [state]. Keeps the order of [areas].
List<AreaSummary> filterWorkflows(
  List<AreaSummary> areas, {
  String query = '',
  WorkflowState state = WorkflowState.all,
}) {
  final wanted = query.trim().toLowerCase();
  return [
    for (final area in areas)
      if (area.name.toLowerCase().contains(wanted) && state.matches(area)) area,
  ];
}

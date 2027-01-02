import '../../data/areas/area_repository.dart';
import '../areas/areas_view_model.dart';
import 'workflow_filter.dart';

/// The list of automations, with what it is narrowed to.
class WorkflowsViewModel extends AreasViewModel {
  WorkflowsViewModel(super.repository);

  String _query = '';
  WorkflowState _state = WorkflowState.all;

  WorkflowState get state => _state;

  /// The loaded automations that pass the search and the state filter.
  List<AreaSummary> get visible =>
      filterWorkflows(items ?? const [], query: _query, state: _state);

  void search(String query) {
    _query = query;
    notifyListeners();
  }

  void show(WorkflowState state) {
    _state = state;
    notifyListeners();
  }
}

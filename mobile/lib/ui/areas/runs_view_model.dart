import '../../data/areas/area_repository.dart';
import 'load_view_model.dart';

class RunsViewModel extends LoadViewModel<Run> {
  RunsViewModel(this._repository, this.areaId);

  final AreaRepository _repository;
  final String areaId;

  /// How many checks without any new event were left out.
  int hiddenChecks = 0;

  @override
  Future<List<Run>> fetch() async {
    final all = await _repository.runs(areaId);
    final shown = all.where((run) => !run.isEmptyCheck).toList();
    hiddenChecks = all.length - shown.length;
    return shown;
  }
}

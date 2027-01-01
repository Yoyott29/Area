import '../../data/areas/area_repository.dart';
import '../areas/load_view_model.dart';

/// One automation, read only. It is loaded as a list of one, to share the
/// loading, error and refresh handling of the other screens.
class WorkflowViewModel extends LoadViewModel<AreaDetail> {
  WorkflowViewModel(this._repository, this.areaId);

  final AreaRepository _repository;
  final String areaId;

  AreaDetail? get detail => items?.firstOrNull;

  /// True while the server is being asked for a run.
  bool starting = false;

  /// Why the last [runNow] could not be asked, or null.
  AreaFailure? runFailure;

  @override
  Future<List<AreaDetail>> fetch() async => [await _repository.detail(areaId)];

  /// Asks for a run now. Returns its id, or null when it could not be asked:
  /// [runFailure] then says why.
  Future<String?> runNow() async {
    if (starting) return null;
    starting = true;
    runFailure = null;
    notifyListeners();
    try {
      return await _repository.checkNow(areaId);
    } on AreaException catch (e) {
      runFailure = e.failure;
    } catch (_) {
      runFailure = AreaFailure.unknown;
    } finally {
      starting = false;
      notifyListeners();
    }
    return null;
  }
}

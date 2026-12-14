import '../../data/areas/area_repository.dart';
import 'load_view_model.dart';

class AreasViewModel extends LoadViewModel<AreaSummary> {
  AreasViewModel(this._repository);

  final AreaRepository _repository;

  /// Automations whose switch is waiting for the server.
  final saving = <String>{};

  @override
  Future<List<AreaSummary>> fetch() => _repository.list();

  /// Moves the switch at once, and back if the change fails. Returns why it
  /// failed so the screen can say so, or null when it worked.
  Future<AreaFailure?> setEnabled(AreaSummary area, bool enabled) async {
    if (!saving.add(area.id)) return null;
    _replace(area.id, enabled);
    try {
      await _repository.setEnabled(area.id, enabled);
      return null;
    } on AreaException catch (e) {
      _replace(area.id, area.enabled);
      return e.failure;
    } catch (_) {
      _replace(area.id, area.enabled);
      return AreaFailure.unknown;
    } finally {
      saving.remove(area.id);
      notifyListeners();
    }
  }

  void _replace(String id, bool enabled) {
    items = [
      for (final a in items ?? <AreaSummary>[])
        a.id == id ? a.copyWith(enabled: enabled) : a,
    ];
    notifyListeners();
  }
}

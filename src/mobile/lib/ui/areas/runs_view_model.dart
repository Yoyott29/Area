import '../../data/areas/area_repository.dart';
import 'load_view_model.dart';

enum CheckResult { done, nothingNew, failed, stillRunning }

class RunsViewModel extends LoadViewModel<Run> {
  RunsViewModel(this._repository, this.areaId);

  final AreaRepository _repository;
  final String areaId;

  /// The server's worker takes a queued run within a few seconds.
  static const _pollInterval = Duration(seconds: 2);
  static const _maxPolls = 15;

  bool checking = false;

  /// How the last "check now" ended. Null before, during, or if it could not
  /// be asked: [checkFailure] then says why.
  CheckResult? checkResult;
  AreaFailure? checkFailure;

  /// Newest first. The server already answers in that order; sorting here keeps
  /// the rule true on the phone whatever the answer. Runs created at the same
  /// instant keep the server's order: `List.sort` is not stable, so the
  /// position is the tie-break.
  @override
  Future<List<Run>> fetch() async {
    final runs = await _repository.runs(areaId);
    final indexed = runs.indexed.toList()
      ..sort((a, b) {
        final byDate = b.$2.createdAt.compareTo(a.$2.createdAt);
        return byDate != 0 ? byDate : a.$1.compareTo(b.$1);
      });
    return [for (final (_, run) in indexed) run];
  }

  /// Runs the automation now and reloads the list until that run is over.
  Future<void> checkNow() async {
    if (checking) return;
    checking = true;
    checkResult = null;
    checkFailure = null;
    notifyListeners();
    try {
      checkResult = await _follow(await _repository.checkNow(areaId));
    } on AreaException catch (e) {
      checkFailure = e.failure;
    } catch (_) {
      checkFailure = AreaFailure.unknown;
    }
    checking = false;
    notifyListeners();
  }

  Future<CheckResult> _follow(String runId) async {
    String? previous;
    for (var i = 0; i < _maxPolls && !disposed; i++) {
      await Future<void>.delayed(_pollInterval);
      final runs = await fetch();
      items = runs;
      notifyListeners();
      final run = runs.where((r) => r.id == runId).firstOrNull;
      if (run == null || run.status == 'queued' || run.status == 'running') {
        continue;
      }
      // Reactions are added one by one: wait until two answers are the same.
      final seen = '${run.status}/${run.steps.length}';
      if (seen != previous) {
        previous = seen;
        continue;
      }
      if (run.displayedStatus == 'failed') return CheckResult.failed;
      return run.isEmptyCheck ? CheckResult.nothingNew : CheckResult.done;
    }
    return CheckResult.stillRunning;
  }
}

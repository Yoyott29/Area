import 'package:flutter/foundation.dart';

import '../../data/areas/area_repository.dart';

/// Loads a list from the server and keeps the last one while reloading.
abstract class LoadViewModel<T> extends ChangeNotifier {
  List<T>? items;
  AreaFailure? failure;
  bool loading = false;
  bool _disposed = false;

  @protected
  bool get disposed => _disposed;

  @protected
  Future<List<T>> fetch();

  Future<void> load() async {
    loading = true;
    failure = null;
    notifyListeners();
    try {
      items = await fetch();
    } on AreaException catch (e) {
      failure = e.failure;
    } catch (_) {
      failure = AreaFailure.unknown;
    }
    loading = false;
    notifyListeners();
  }

  /// The screen may be closed while a request is still running.
  @override
  void notifyListeners() {
    if (!_disposed) super.notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}

import 'package:flutter/foundation.dart';

import 'account_source.dart';

/// Loads the e-mail of the signed-in user.
class SettingsViewModel extends ChangeNotifier {
  SettingsViewModel(this._account);

  final AccountSource _account;

  /// Null while loading, and when the server did not give it.
  String? email;
  bool loading = false;
  bool _disposed = false;

  Future<void> load() async {
    loading = true;
    notifyListeners();
    try {
      email = await _account.email();
    } catch (_) {
      // The rest of the screen does not need it: the view says it is missing.
      email = null;
    }
    loading = false;
    notifyListeners();
  }

  /// The screen may be closed while the request is still running.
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

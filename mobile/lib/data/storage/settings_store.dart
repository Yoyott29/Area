import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Non-secret app settings. Tokens will go to secure storage, not here.
class SettingsStore extends ChangeNotifier {
  SettingsStore(this._prefs);

  static const _serverUrlKey = 'server_url';

  static const _languageKey = 'language';

  final SharedPreferences _prefs;

  /// 'fr' or 'en' once chosen in the app; null to follow the phone.
  String? get language => _prefs.getString(_languageKey);

  Future<void> saveLanguage(String code) async {
    await _prefs.setString(_languageKey, code);
    notifyListeners();
  }

  String? get serverUrl => _prefs.getString(_serverUrlKey);

  Future<void> saveServerUrl(String url) async {
    await _prefs.setString(_serverUrlKey, url);
    notifyListeners();
  }

  Future<void> clearServerUrl() async {
    await _prefs.remove(_serverUrlKey);
    notifyListeners();
  }
}

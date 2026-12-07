import 'package:flutter/foundation.dart';

import '../../data/api/server_probe.dart';
import '../../data/storage/settings_store.dart';

enum ServerAddressStatus {
  idle,
  checking,
  saved,
  invalidUrl,
  unreachable,
  notAreaServer,
}

class ServerAddressViewModel extends ChangeNotifier {
  ServerAddressViewModel({
    required SettingsStore settings,
    required ServerProbe probe,
  })  : _settings = settings,
        _probe = probe;

  final SettingsStore _settings;
  final ServerProbe _probe;

  ServerAddressStatus status = ServerAddressStatus.idle;

  String get initialUrl => _settings.serverUrl ?? '';

  /// Returns a normalised http(s) URL without trailing slash, or null.
  static Uri? parse(String input) {
    final uri = Uri.tryParse(input.trim());
    if (uri == null ||
        !(uri.scheme == 'http' || uri.scheme == 'https') ||
        uri.host.isEmpty) {
      return null;
    }
    final path = uri.path.endsWith('/')
        ? uri.path.substring(0, uri.path.length - 1)
        : uri.path;
    // Rebuilt from parts so that no query or fragment (and no `?#`) is kept.
    return Uri(
      scheme: uri.scheme,
      host: uri.host,
      port: uri.hasPort ? uri.port : null,
      path: path,
    );
  }

  Future<void> submit(String input) async {
    if (status == ServerAddressStatus.checking) return;
    final uri = parse(input);
    if (uri == null) {
      _set(ServerAddressStatus.invalidUrl);
      return;
    }
    _set(ServerAddressStatus.checking);
    final result = await _probe.check(uri);
    switch (result) {
      case ProbeResult.ok:
        await _settings.saveServerUrl(uri.toString());
        _set(ServerAddressStatus.saved);
      case ProbeResult.unreachable:
        _set(ServerAddressStatus.unreachable);
      case ProbeResult.notAreaServer:
        _set(ServerAddressStatus.notAreaServer);
    }
  }

  void _set(ServerAddressStatus value) {
    status = value;
    notifyListeners();
  }
}

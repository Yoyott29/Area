import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// What the server returns on login: a bearer token and the time it stops working.
/// The API has no refresh token (yet), so an expired session means logging in again.
class Session {
  const Session({required this.accessToken, required this.expiresAt});

  final String accessToken;
  final DateTime expiresAt;

  bool get isExpired => !expiresAt.isAfter(DateTime.now());
}

/// Where the session is kept between launches.
abstract class SessionStorage {
  Future<Session?> read();
  Future<void> write(Session session);
  Future<void> clear();
}

/// Android Keystore-backed storage (`flutter_secure_storage`). The token never goes to
/// `shared_preferences`, which is a plain file.
class SecureSessionStorage implements SessionStorage {
  SecureSessionStorage([FlutterSecureStorage? storage])
      : _storage = storage ?? const FlutterSecureStorage();

  static const _tokenKey = 'access_token';
  static const _expiresKey = 'access_token_expires_at';

  final FlutterSecureStorage _storage;

  @override
  Future<Session?> read() async {
    final token = await _storage.read(key: _tokenKey);
    final expires =
        DateTime.tryParse(await _storage.read(key: _expiresKey) ?? '');
    if (token == null || expires == null) return null;
    return Session(accessToken: token, expiresAt: expires);
  }

  @override
  Future<void> write(Session session) async {
    await _storage.write(key: _tokenKey, value: session.accessToken);
    await _storage.write(
      key: _expiresKey,
      value: session.expiresAt.toUtc().toIso8601String(),
    );
  }

  @override
  Future<void> clear() async {
    await _storage.delete(key: _tokenKey);
    await _storage.delete(key: _expiresKey);
  }
}

/// Keeps nothing on disk: for tests.
class MemorySessionStorage implements SessionStorage {
  MemorySessionStorage([this._session]);

  Session? _session;

  @override
  Future<Session?> read() async => _session;

  @override
  Future<void> write(Session session) async => _session = session;

  @override
  Future<void> clear() async => _session = null;
}

/// The current login state of the app. The router listens to it.
class SessionStore extends ChangeNotifier {
  SessionStore(this._storage);

  final SessionStorage _storage;
  Session? _session;

  /// Logged in with a token that has not expired yet.
  bool get isLoggedIn => _session != null && !_session!.isExpired;

  String? get accessToken => isLoggedIn ? _session!.accessToken : null;

  /// Reads the saved session once, at startup. An expired one is dropped.
  Future<void> load() async {
    Session? saved;
    try {
      saved = await _storage.read();
    } catch (_) {
      // The Keystore can refuse to decrypt (backup restored on another phone, reset lock
      // screen): behave as logged out instead of crashing at startup.
      saved = null;
    }
    if (saved != null && saved.isExpired) {
      await _storage.clear();
      return;
    }
    _session = saved;
  }

  Future<void> save(Session session) async {
    await _storage.write(session);
    _session = session;
    notifyListeners();
  }

  Future<void> clear() async {
    await _storage.clear();
    if (_session == null) return;
    _session = null;
    notifyListeners();
  }
}

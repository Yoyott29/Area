import 'package:dio/dio.dart';

import '../storage/session_store.dart';

enum AuthFailure {
  /// Wrong e-mail or password (HTTP 401).
  invalidCredentials,

  /// The e-mail is already registered (HTTP 409).
  emailTaken,

  /// The server refused a field (HTTP 400); see [AuthException.fieldErrors].
  validation,

  /// No answer: wrong address, no network, timeout.
  unreachable,

  /// The server answered with an error (5xx).
  server,

  unknown,
}

class AuthException implements Exception {
  const AuthException(this.failure, [this.fieldCodes = const {}]);

  final AuthFailure failure;

  /// For [AuthFailure.validation]: the server's stable error codes by lower-cased
  /// field name (`email`, `password`). Its messages are in French only, so the
  /// app writes its own from these.
  final Map<String, List<String>> fieldCodes;

  @override
  String toString() => 'AuthException($failure, $fieldCodes)';
}

/// The two authentication calls of the API (`/auth/register`, `/auth/login`).
abstract class AuthRepository {
  Future<void> register(String email, String password);
  Future<Session> login(String email, String password);
}

class HttpAuthRepository implements AuthRepository {
  HttpAuthRepository(this._dio);

  final Dio _dio;

  @override
  Future<void> register(String email, String password) async {
    await _post('/auth/register', email, password);
  }

  @override
  Future<Session> login(String email, String password) async {
    final data = await _post('/auth/login', email, password);
    if (data is! Map || data['accessToken'] is! String) {
      throw const AuthException(AuthFailure.unknown);
    }
    final expiresAt = DateTime.tryParse('${data['expiresAt']}');
    if (expiresAt == null) throw const AuthException(AuthFailure.unknown);
    return Session(
      accessToken: data['accessToken'] as String,
      expiresAt: expiresAt,
    );
  }

  Future<dynamic> _post(String path, String email, String password) async {
    try {
      final res = await _dio.post<dynamic>(
        path,
        data: {'email': email, 'password': password},
      );
      return res.data;
    } on DioException catch (e) {
      throw _toException(e);
    }
  }

  AuthException _toException(DioException e) {
    final res = e.response;
    if (res == null) return const AuthException(AuthFailure.unreachable);
    final status = res.statusCode ?? 0;
    if (status == 401) {
      return const AuthException(AuthFailure.invalidCredentials);
    }
    if (status == 409) {
      return const AuthException(AuthFailure.emailTaken);
    }
    if (status == 400) {
      return AuthException(AuthFailure.validation, _fieldCodes(res.data));
    }
    if (status >= 500) {
      return const AuthException(AuthFailure.server);
    }
    return const AuthException(AuthFailure.unknown);
  }

  /// Reads `errors` and `codes` of an RFC 9457 validation problem. A field
  /// without a code still counts as refused.
  Map<String, List<String>> _fieldCodes(dynamic body) {
    final result = <String, List<String>>{};
    if (body is Map && body['errors'] is Map) {
      final codes = body['codes'];
      for (final field in (body['errors'] as Map).keys) {
        final list = codes is Map ? codes[field] : null;
        result['$field'.toLowerCase()] = [
          if (list is List)
            for (final code in list) '$code',
        ];
      }
    }
    return result;
  }
}

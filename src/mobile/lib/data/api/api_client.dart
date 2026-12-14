import 'package:dio/dio.dart';

import '../storage/session_store.dart';
import '../storage/settings_store.dart';

/// The one HTTP client of the app.
///
/// - The base URL is read at every request, because the user can change the server address.
/// - The bearer token is added to every request while the session is valid.
/// - A 401 on a request that carried a token means the session is over: it is cleared and
///   the router sends the user back to the login screen. A 401 on `/auth/login` (the request
///   has no token) is just "wrong password" and is left to the caller.
Dio createApiClient(SettingsStore settings, SessionStore session) {
  final dio = Dio(BaseOptions(
    connectTimeout: const Duration(seconds: 8),
    receiveTimeout: const Duration(seconds: 15),
    headers: {'Accept': 'application/json'},
  ));
  dio.interceptors.add(InterceptorsWrapper(
    onRequest: (options, handler) {
      options.baseUrl = settings.serverUrl ?? '';
      final token = session.accessToken;
      if (token != null) options.headers['Authorization'] = 'Bearer $token';
      handler.next(options);
    },
    onError: (error, handler) {
      final hadToken =
          error.requestOptions.headers.containsKey('Authorization');
      if (error.response?.statusCode == 401 && hadToken) {
        session.clear();
      }
      handler.next(error);
    },
  ));
  return dio;
}

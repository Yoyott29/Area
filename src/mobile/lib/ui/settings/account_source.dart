import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart';

/// Who is signed in, according to the server.
abstract class AccountSource {
  Future<String> email();
}

/// Calls `GET /me`.
class HttpAccountSource implements AccountSource {
  HttpAccountSource(this._dio);

  final Dio _dio;

  @override
  Future<String> email() async {
    final res = await _dio.get<dynamic>('/me');
    final data = res.data;
    if (data is Map && data['email'] is String) return data['email'] as String;
    throw const FormatException('GET /me: no email in the answer');
  }
}

/// Replaces the HTTP [AccountSource] below it: the tests use it to stay off the
/// network.
class AccountScope extends InheritedWidget {
  const AccountScope({
    super.key,
    required this.account,
    required super.child,
  });

  final AccountSource account;

  static AccountSource? maybeOf(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<AccountScope>()?.account;

  @override
  bool updateShouldNotify(AccountScope oldWidget) =>
      account != oldWidget.account;
}

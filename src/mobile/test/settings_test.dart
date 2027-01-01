import 'package:area_mobile/ui/settings/account_source.dart';
import 'package:area_mobile/ui/widgets/language_switcher.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

/// Answers every request with [body] and keeps the last path asked for.
class _JsonAdapter implements HttpClientAdapter {
  _JsonAdapter(this.body);
  final String body;
  String? path;

  @override
  void close({bool force = false}) {}

  @override
  Future<ResponseBody> fetch(RequestOptions options,
      Stream<List<int>>? requestStream, Future<void>? cancelFuture) async {
    path = options.path;
    return ResponseBody.fromString(
      body,
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }
}

Dio _dio(_JsonAdapter adapter) =>
    Dio(BaseOptions(baseUrl: 'http://x'))..httpClientAdapter = adapter;

void main() {
  group('HttpAccountSource', () {
    test('reads the e-mail of GET /me', () async {
      final adapter =
          _JsonAdapter('{"id": "u1", "email": "a@b.co", "locale": "fr"}');
      expect(await HttpAccountSource(_dio(adapter)).email(), 'a@b.co');
      expect(adapter.path, '/me');
    });

    test('refuses an answer without an e-mail', () async {
      final source = HttpAccountSource(_dio(_JsonAdapter('{}')));
      await expectLater(source.email(), throwsFormatException);
    });
  });

  Future<void> openSettings(WidgetTester tester, {Exception? error}) async {
    final h = await makeHarness(
        serverUrl: 'http://s:8080', savedSession: validSession());
    h.account.error = error;
    await pumpApp(tester, h);
    await openPage(tester, 'Settings');
  }

  testWidgets('shows the server, the language, the e-mail and the sign-out',
      (tester) async {
    await openSettings(tester);
    expect(find.text('Connected to http://s:8080'), findsOneWidget);
    expect(find.text('Change server'), findsOneWidget);
    expect(find.byType(LanguageSwitcher), findsOneWidget);
    expect(find.text('alice@example.com'), findsOneWidget);
    expect(find.text('Log out'), findsOneWidget);
  });

  testWidgets('without the e-mail, the rest of the screen still shows',
      (tester) async {
    await openSettings(tester, error: Exception('no answer'));
    expect(find.text('The email could not be loaded.'), findsOneWidget);
    expect(find.text('Change server'), findsOneWidget);
    expect(find.text('Log out'), findsOneWidget);
  });
}

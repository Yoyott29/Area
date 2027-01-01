import 'package:area_mobile/data/auth/auth_repository.dart';
import 'package:area_mobile/data/storage/session_store.dart';
import 'package:area_mobile/ui/auth/auth_form_view_model.dart';
import 'package:area_mobile/ui/workflows/workflows_view.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

DioException _error(int? status, [Object? data]) {
  final req = RequestOptions(path: '/x');
  return DioException(
    requestOptions: req,
    response: status == null
        ? null
        : Response(requestOptions: req, statusCode: status, data: data),
  );
}

class _FailingAdapter implements HttpClientAdapter {
  _FailingAdapter(this.status, [this.data]);
  final int? status;
  final Object? data;

  @override
  void close({bool force = false}) {}

  @override
  Future<ResponseBody> fetch(RequestOptions options,
      Stream<List<int>>? requestStream, Future<void>? cancelFuture) async {
    throw _error(status, data);
  }
}

Future<AuthException> _loginFailure(int? status, [Object? data]) async {
  final dio = Dio(BaseOptions(baseUrl: 'http://x'))
    ..httpClientAdapter = _FailingAdapter(status, data);
  try {
    await HttpAuthRepository(dio).login('a@b.co', 'pw');
  } on AuthException catch (e) {
    return e;
  }
  fail('expected an AuthException');
}

void main() {
  group('HttpAuthRepository error mapping', () {
    test('no response is unreachable', () async {
      expect((await _loginFailure(null)).failure, AuthFailure.unreachable);
    });
    test('401 is invalid credentials', () async {
      expect(
          (await _loginFailure(401)).failure, AuthFailure.invalidCredentials);
    });
    test('409 is email taken', () async {
      expect((await _loginFailure(409)).failure, AuthFailure.emailTaken);
    });
    test('500 is a server error', () async {
      expect((await _loginFailure(503)).failure, AuthFailure.server);
    });
    test('400 keeps the field codes, keys lower-cased', () async {
      final e = await _loginFailure(400, {
        'errors': {
          'Email': ['Saisissez une adresse e-mail.'],
        },
        'codes': {
          'Email': ['bad_format'],
        },
      });
      expect(e.failure, AuthFailure.validation);
      expect(e.fieldCodes['email'], ['bad_format']);
    });
  });

  group('SessionStore', () {
    test('an expired saved session is dropped on load', () async {
      final storage = MemorySessionStorage(expiredSession());
      final store = SessionStore(storage);
      await store.load();
      expect(store.isLoggedIn, isFalse);
      expect(await storage.read(), isNull);
    });

    test('save then clear notifies listeners once each', () async {
      final store = SessionStore(MemorySessionStorage());
      await store.load();
      var calls = 0;
      store.addListener(() => calls++);
      await store.save(validSession());
      expect(store.isLoggedIn, isTrue);
      expect(store.accessToken, 'saved-token');
      await store.clear();
      await store.clear();
      expect(store.isLoggedIn, isFalse);
      expect(calls, 2);
    });
  });

  group('view models', () {
    test('invalid email and empty password never reach the network', () async {
      final auth = FakeAuth();
      final vm = LoginViewModel(
          auth: auth, session: SessionStore(MemorySessionStorage()));
      await vm.submit('nope', '');
      expect(vm.emailInvalid, isTrue);
      expect(vm.passwordMissing, isTrue);
      expect(auth.calls, isEmpty);
    });

    test('register creates the account then logs in', () async {
      final auth = FakeAuth();
      final session = SessionStore(MemorySessionStorage());
      final vm = RegisterViewModel(auth: auth, session: session);
      await vm.submit(' a@b.co ', 'secret');
      expect(auth.calls, ['register a@b.co secret', 'login a@b.co secret']);
      expect(vm.status, AuthStatus.success);
      expect(session.isLoggedIn, isTrue);
    });

    test('server field codes are exposed', () async {
      final auth = FakeAuth()
        ..registerError = const AuthException(AuthFailure.validation, {
          'password': ['password_length'],
        });
      final vm = RegisterViewModel(
          auth: auth, session: SessionStore(MemorySessionStorage()));
      await vm.submit('a@b.co', 'x');
      expect(vm.status, AuthStatus.failure);
      expect(vm.passwordCode, 'password_length');
    });
  });

  group('screens', () {
    testWidgets('no session redirects to the login screen', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      await pumpApp(tester, h);
      expect(find.text('Log in'), findsWidgets);
      expect(find.byType(TextField), findsNWidgets(2));
    });

    testWidgets('an expired session redirects to the login screen',
        (tester) async {
      final h = await makeHarness(
          serverUrl: 'http://s:8080', savedSession: expiredSession());
      await pumpApp(tester, h);
      expect(find.text('Log in'), findsWidgets);
    });

    testWidgets('login success opens the home screen', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      await pumpApp(tester, h);
      await fillAndSubmit(tester, email: 'a@b.co', password: 'secret');
      expect(h.auth.calls, ['login a@b.co secret']);
      expect(find.byType(WorkflowsView), findsOneWidget);
      expect((await h.storage.read())?.accessToken, 'token-123');
    });

    testWidgets('wrong password shows an error and stays on login',
        (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      h.auth.loginError = const AuthException(AuthFailure.invalidCredentials);
      await pumpApp(tester, h);
      await fillAndSubmit(tester, email: 'a@b.co', password: 'bad');
      expect(find.text('Wrong email or password.'), findsOneWidget);
      expect(h.session.isLoggedIn, isFalse);
    });

    testWidgets('unreachable server shows the network error', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      h.auth.loginError = const AuthException(AuthFailure.unreachable);
      await pumpApp(tester, h);
      await fillAndSubmit(tester, email: 'a@b.co', password: 'pw');
      expect(find.textContaining('cannot be reached'), findsOneWidget);
    });

    testWidgets('empty fields show field errors', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      await pumpApp(tester, h);
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(find.text('Enter a valid email address.'), findsOneWidget);
      expect(find.text('Enter your password.'), findsOneWidget);
      expect(h.auth.calls, isEmpty);
    });

    testWidgets('register: email already taken (409)', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      h.auth.registerError = const AuthException(AuthFailure.emailTaken);
      await pumpApp(tester, h);
      await tester.tap(find.text('Create an account'));
      await tester.pumpAndSettle();
      await fillAndSubmit(tester, email: 'a@b.co', password: 'secret');
      expect(find.text('An account already exists with this email.'),
          findsOneWidget);
    });

    testWidgets('server refusals are written in the language of the app',
        (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      h.auth.registerError = const AuthException(AuthFailure.validation, {
        'email': [],
        'password': ['password_length'],
      });
      await pumpApp(tester, h);
      await tester.tap(find.text('Create an account'));
      await tester.pumpAndSettle();
      await fillAndSubmit(tester, email: 'a@b.co', password: 'x');
      expect(
          find.text('The password needs 8 to 128 characters.'), findsOneWidget);
      expect(find.text('The server refused this value.'), findsOneWidget);
    });

    testWidgets('register success logs in and opens home', (tester) async {
      final h = await makeHarness(serverUrl: 'http://s:8080');
      await pumpApp(tester, h);
      await tester.tap(find.text('Create an account'));
      await tester.pumpAndSettle();
      await fillAndSubmit(tester, email: 'a@b.co', password: 'secret');
      expect(find.byType(WorkflowsView), findsOneWidget);
    });

    testWidgets('logout returns to the login screen', (tester) async {
      final h = await makeHarness(
          serverUrl: 'http://s:8080', savedSession: validSession());
      await pumpApp(tester, h);
      await openPage(tester, 'Settings');
      await tester.tap(find.text('Log out'));
      await tester.pumpAndSettle();
      expect(find.text('Log in'), findsWidgets);
      expect(await h.storage.read(), isNull);
    });

    testWidgets('the login screen meets the accessibility guidelines',
        (tester) async {
      final handle = tester.ensureSemantics();
      final h = await makeHarness(serverUrl: 'http://s:8080');
      await pumpApp(tester, h);
      await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
      await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
      await expectLater(tester, meetsGuideline(textContrastGuideline));
      handle.dispose();
    });
  });
}

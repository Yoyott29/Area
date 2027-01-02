import 'dart:async';

import 'package:area_mobile/app.dart';
import 'package:area_mobile/data/api/server_probe.dart';
import 'package:area_mobile/data/areas/area_repository.dart';
import 'package:area_mobile/data/auth/auth_repository.dart';
import 'package:area_mobile/data/storage/session_store.dart';
import 'package:area_mobile/data/storage/settings_store.dart';
import 'package:area_mobile/ui/settings/account_source.dart';
import 'package:area_mobile/ui/widgets/top_menu.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';

class FakeProbe implements ServerProbe {
  FakeProbe(this.result);
  final ProbeResult result;
  Uri? lastChecked;

  @override
  Future<ProbeResult> check(Uri baseUrl) async {
    lastChecked = baseUrl;
    return result;
  }
}

/// Records the calls and answers with what the test configured.
class FakeAuth implements AuthRepository {
  AuthException? loginError;
  AuthException? registerError;
  final calls = <String>[];

  static final session = Session(
    accessToken: 'token-123',
    expiresAt: DateTime.now().add(const Duration(hours: 1)),
  );

  @override
  Future<Session> login(String email, String password) async {
    calls.add('login $email $password');
    if (loginError != null) throw loginError!;
    return session;
  }

  @override
  Future<void> register(String email, String password) async {
    calls.add('register $email $password');
    if (registerError != null) throw registerError!;
  }
}

class FakeAreas implements AreaRepository {
  List<AreaSummary> areas = [];
  List<Run> runList = [];
  AreaException? listError;
  AreaException? toggleError;
  final calls = <String>[];

  @override
  Future<List<AreaSummary>> list() async {
    calls.add('list');
    if (listError != null) throw listError!;
    return areas;
  }

  /// What [detail] answers. When null, a bare workflow made from [areas].
  AreaDetail? areaDetail;

  /// When set, the next [detail] calls fail with it.
  AreaException? detailError;

  @override
  Future<AreaDetail> detail(String areaId) async {
    calls.add('detail $areaId');
    if (detailError != null) throw detailError!;
    if (areaDetail != null) return areaDetail!;
    final area = areas.firstWhere((a) => a.id == areaId);
    return AreaDetail(
      id: area.id,
      name: area.name,
      enabled: area.enabled,
      triggerType: area.triggerType,
    );
  }

  @override
  Future<void> setEnabled(String areaId, bool enabled) async {
    calls.add('setEnabled $areaId $enabled');
    if (toggleError != null) throw toggleError!;
  }

  /// When set, the next [runs] calls fail with it.
  AreaException? runsError;

  /// When set, [runs] waits for it: lets a test look at the loading state.
  Completer<void>? runsGate;

  @override
  Future<List<Run>> runs(String areaId) async {
    calls.add('runs $areaId');
    await runsGate?.future;
    if (runsError != null) throw runsError!;
    return runList;
  }

  /// Added to [runList] when a check is asked for, as the server would.
  Run? nextRun;
  AreaException? checkError;

  @override
  Future<String> checkNow(String areaId) async {
    calls.add('checkNow $areaId');
    if (checkError != null) throw checkError!;
    final run = nextRun!;
    runList = [run, ...runList];
    return run.id;
  }
}

class FakeAccount implements AccountSource {
  /// When set, [email] fails with it.
  Exception? error;

  @override
  Future<String> email() async {
    if (error != null) throw error!;
    return 'alice@example.com';
  }
}

class Harness {
  Harness(this.settings, this.session, this.storage, this.auth, this.probe);

  final SettingsStore settings;
  final SessionStore session;
  final MemorySessionStorage storage;
  final FakeAuth auth;
  final FakeProbe probe;
  final areas = FakeAreas();
  final account = FakeAccount();

  Widget get app => AccountScope(
        account: account,
        child: AreaApp(
          settings: settings,
          session: session,
          probe: probe,
          auth: auth,
          areas: areas,
        ),
      );
}

Future<Harness> makeHarness({
  String? serverUrl,
  Session? savedSession,
  ProbeResult probe = ProbeResult.ok,
}) async {
  SharedPreferences.setMockInitialValues({
    if (serverUrl != null) 'server_url': serverUrl,
  });
  final settings = SettingsStore(await SharedPreferences.getInstance());
  final storage = MemorySessionStorage(savedSession);
  final session = SessionStore(storage);
  await session.load();
  return Harness(settings, session, storage, FakeAuth(), FakeProbe(probe));
}

Session validSession() => Session(
      accessToken: 'saved-token',
      expiresAt: DateTime.now().add(const Duration(hours: 1)),
    );

Session expiredSession() => Session(
      accessToken: 'old-token',
      expiresAt: DateTime.now().subtract(const Duration(minutes: 1)),
    );

Future<void> pumpApp(WidgetTester tester, Harness h) async {
  await tester.pumpWidget(h.app);
  await tester.pumpAndSettle();
}

/// Opens the top menu and picks the page called [label].
Future<void> openPage(WidgetTester tester, String label) async {
  await tester.tap(find.byType(TopMenu));
  await tester.pumpAndSettle();
  await tester.tap(find.widgetWithText(PopupMenuItem<AppPage>, label));
  await tester.pumpAndSettle();
}

/// Opens the automation called [name] from the list.
Future<void> openWorkflow(WidgetTester tester, String name) async {
  await tester.tap(find.text(name));
  await tester.pumpAndSettle();
}

/// A phone tall enough to show a whole list: what is scrolled away is not found.
void useTallScreen(WidgetTester tester) {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = const Size(400, 1600);
  addTearDown(tester.view.reset);
}

/// Fills the two fields of a login or register form and taps the main button.
Future<void> fillAndSubmit(
  WidgetTester tester, {
  required String email,
  required String password,
}) async {
  final fields = find.byType(TextField);
  await tester.enterText(fields.at(0), email);
  await tester.enterText(fields.at(1), password);
  await tester.tap(find.byType(FilledButton));
  await tester.pumpAndSettle();
}

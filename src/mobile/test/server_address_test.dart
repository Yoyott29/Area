import 'package:area_mobile/data/api/server_probe.dart';
import 'package:area_mobile/ui/settings/server_address_view_model.dart';
import 'package:area_mobile/ui/workflows/workflows_view.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

void main() {
  group('ServerAddressViewModel.parse', () {
    test('accepts http and https, drops the trailing slash', () {
      expect(ServerAddressViewModel.parse('http://10.0.2.2:8080/').toString(),
          'http://10.0.2.2:8080');
      expect(ServerAddressViewModel.parse(' https://area.example.com ')!.host,
          'area.example.com');
    });

    test('rejects other schemes and empty hosts', () {
      expect(ServerAddressViewModel.parse('ftp://host'), isNull);
      expect(ServerAddressViewModel.parse('192.168.1.10:8080'), isNull);
      expect(ServerAddressViewModel.parse('http://'), isNull);
      expect(ServerAddressViewModel.parse(''), isNull);
    });
  });

  testWidgets('first launch asks for the server address', (tester) async {
    final h = await makeHarness();
    await pumpApp(tester, h);
    expect(find.byType(TextField), findsOneWidget);
    expect(find.text('Server address'), findsWidgets);
  });

  testWidgets('a reachable server is saved, then the login screen opens',
      (tester) async {
    final h = await makeHarness();
    await pumpApp(tester, h);

    await tester.enterText(find.byType(TextField), 'http://10.0.2.2:8080/');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(h.settings.serverUrl, 'http://10.0.2.2:8080');
    expect(h.probe.lastChecked.toString(), 'http://10.0.2.2:8080');
    expect(find.text('Log in'), findsWidgets);
  });

  testWidgets('an unreachable server shows an error and saves nothing',
      (tester) async {
    final h = await makeHarness(probe: ProbeResult.unreachable);
    await pumpApp(tester, h);

    await tester.enterText(find.byType(TextField), 'http://10.0.2.2:8080');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(h.settings.serverUrl, isNull);
    expect(find.textContaining('cannot be reached'), findsOneWidget);
  });

  testWidgets('an invalid address is refused before any network call',
      (tester) async {
    final h = await makeHarness();
    await pumpApp(tester, h);

    await tester.enterText(find.byType(TextField), 'not an address');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(h.probe.lastChecked, isNull);
    expect(find.textContaining('valid address'), findsOneWidget);
  });

  testWidgets('a saved address and a valid session open the home screen',
      (tester) async {
    final h = await makeHarness(
        serverUrl: 'http://10.0.2.2:8080', savedSession: validSession());
    await pumpApp(tester, h);
    expect(find.byType(WorkflowsView), findsOneWidget);
  });

  testWidgets('changing to another server logs out', (tester) async {
    final h = await makeHarness(
        serverUrl: 'http://10.0.2.2:8080', savedSession: validSession());
    await pumpApp(tester, h);

    await openPage(tester, 'Settings');
    await tester.tap(find.text('Change server'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), 'http://192.168.1.10:8080');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(h.settings.serverUrl, 'http://192.168.1.10:8080');
    expect(h.session.isLoggedIn, isFalse);
    expect(await h.storage.read(), isNull);
    expect(find.text('Log in'), findsWidgets);
  });

  testWidgets('keeping the same server keeps the session', (tester) async {
    final h = await makeHarness(
        serverUrl: 'http://10.0.2.2:8080', savedSession: validSession());
    await pumpApp(tester, h);

    await openPage(tester, 'Settings');
    await tester.tap(find.text('Change server'));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(h.session.isLoggedIn, isTrue);
    expect(find.byType(WorkflowsView), findsOneWidget);
  });

  testWidgets('the address screen meets the accessibility guidelines',
      (tester) async {
    final handle = tester.ensureSemantics();
    final h = await makeHarness();
    await pumpApp(tester, h);

    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await expectLater(tester, meetsGuideline(textContrastGuideline));
    handle.dispose();
  });
}

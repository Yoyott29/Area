import 'package:area_mobile/app.dart';
import 'package:area_mobile/data/api/server_probe.dart';
import 'package:area_mobile/data/storage/settings_store.dart';
import 'package:area_mobile/ui/settings/server_address_view_model.dart';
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

Future<SettingsStore> _store([Map<String, Object> values = const {}]) async {
  SharedPreferences.setMockInitialValues(values);
  return SettingsStore(await SharedPreferences.getInstance());
}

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
    final settings = await _store();
    await tester.pumpWidget(
        AreaApp(settings: settings, probe: FakeProbe(ProbeResult.ok)));
    await tester.pumpAndSettle();
    expect(find.byType(TextField), findsOneWidget);
    expect(find.text('Server address'), findsWidgets);
  });

  testWidgets('a reachable server is saved and opens the home screen',
      (tester) async {
    final settings = await _store();
    final probe = FakeProbe(ProbeResult.ok);
    await tester.pumpWidget(AreaApp(settings: settings, probe: probe));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'http://10.0.2.2:8080/');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(settings.serverUrl, 'http://10.0.2.2:8080');
    expect(probe.lastChecked.toString(), 'http://10.0.2.2:8080');
    expect(find.text('Connected to http://10.0.2.2:8080'), findsOneWidget);
  });

  testWidgets('an unreachable server shows an error and saves nothing',
      (tester) async {
    final settings = await _store();
    await tester.pumpWidget(
        AreaApp(settings: settings, probe: FakeProbe(ProbeResult.unreachable)));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'http://10.0.2.2:8080');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(settings.serverUrl, isNull);
    expect(find.textContaining('cannot be reached'), findsOneWidget);
  });

  testWidgets('an invalid address is refused before any network call',
      (tester) async {
    final settings = await _store();
    final probe = FakeProbe(ProbeResult.ok);
    await tester.pumpWidget(AreaApp(settings: settings, probe: probe));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'not an address');
    await tester.tap(find.byType(FilledButton));
    await tester.pumpAndSettle();

    expect(probe.lastChecked, isNull);
    expect(find.textContaining('valid address'), findsOneWidget);
  });

  testWidgets('a saved address skips the configuration screen', (tester) async {
    final settings = await _store({'server_url': 'http://10.0.2.2:8080'});
    await tester.pumpWidget(
        AreaApp(settings: settings, probe: FakeProbe(ProbeResult.ok)));
    await tester.pumpAndSettle();
    expect(find.text('Connected to http://10.0.2.2:8080'), findsOneWidget);
  });

  testWidgets('the address screen meets the accessibility guidelines',
      (tester) async {
    final handle = tester.ensureSemantics();
    final settings = await _store();
    await tester.pumpWidget(
        AreaApp(settings: settings, probe: FakeProbe(ProbeResult.ok)));
    await tester.pumpAndSettle();

    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await expectLater(tester, meetsGuideline(textContrastGuideline));
    handle.dispose();
  });
}

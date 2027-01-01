import 'package:area_mobile/ui/settings/settings_view.dart';
import 'package:area_mobile/ui/widgets/top_menu.dart';
import 'package:area_mobile/ui/workflows/workflows_view.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';

import 'test_helpers.dart';

Future<void> _open(WidgetTester tester, {String? language}) async {
  final h = await makeHarness(
      serverUrl: 'http://s:8080', savedSession: validSession());
  if (language != null) await h.settings.saveLanguage(language);
  await pumpApp(tester, h);
}

String _location(WidgetTester tester) {
  final router = GoRouter.of(tester.element(find.byType(TopMenu)));
  return router.routerDelegate.currentConfiguration.uri.path;
}

void main() {
  testWidgets('the app opens on the workflows', (tester) async {
    await _open(tester);
    expect(_location(tester), '/workflows');
    expect(find.byType(WorkflowsView), findsOneWidget);
  });

  const entries = [
    ('Dashboard', '/dashboard', PlaceholderView),
    ('Workflows', '/workflows', WorkflowsView),
    ('Services', '/services', PlaceholderView),
    ('Logs', '/logs', PlaceholderView),
    ('Settings', '/settings', SettingsView),
  ];
  for (final (label, path, screen) in entries) {
    testWidgets('the menu entry $label opens its page', (tester) async {
      await _open(tester);
      // Start from another page, so that every entry has to navigate.
      await openPage(tester, label == 'Logs' ? 'Services' : 'Logs');
      await openPage(tester, label);
      expect(_location(tester), path);
      expect(find.byType(screen), findsOneWidget);
      expect(
        find.descendant(of: find.byType(TopMenu), matching: find.text(label)),
        findsOneWidget,
      );
    });
  }

  testWidgets('the open menu lists five pages and marks the current one',
      (tester) async {
    await _open(tester);
    await tester.tap(find.byType(TopMenu));
    await tester.pumpAndSettle();
    expect(find.byType(PopupMenuItem<AppPage>), findsNWidgets(5));
    expect(find.byIcon(Icons.check), findsOneWidget);
    expect(
      find.descendant(
        of: find.widgetWithText(PopupMenuItem<AppPage>, 'Workflows'),
        matching: find.byIcon(Icons.check),
      ),
      findsOneWidget,
    );
  });

  testWidgets('the menu is in French when the app is', (tester) async {
    await _open(tester, language: 'fr');
    await openPage(tester, 'Tableau de bord');
    expect(_location(tester), '/dashboard');
    await openPage(tester, 'Paramètres');
    expect(_location(tester), '/settings');
  });

  testWidgets('the menu button meets the accessibility guidelines',
      (tester) async {
    final handle = tester.ensureSemantics();
    await _open(tester);
    await openPage(tester, 'Dashboard');
    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await expectLater(tester, meetsGuideline(textContrastGuideline));
    handle.dispose();
  });
}

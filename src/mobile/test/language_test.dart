import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

void main() {
  testWidgets('FR and EN change the language at once and are remembered',
      (tester) async {
    final h = await makeHarness(serverUrl: 'http://x:8080');
    await pumpApp(tester, h);
    expect(find.text('Password'), findsOneWidget);

    await tester.tap(find.text('FR'));
    await tester.pumpAndSettle();
    expect(find.text('Mot de passe'), findsOneWidget);
    expect(h.settings.language, 'fr');

    // A new app on the same settings starts in French.
    await tester.pumpWidget(const SizedBox());
    await pumpApp(tester, h);
    expect(find.text('Mot de passe'), findsOneWidget);

    await tester.tap(find.text('EN'));
    await tester.pumpAndSettle();
    expect(find.text('Password'), findsOneWidget);
  });

  testWidgets('what was typed stays when the language changes', (tester) async {
    final h = await makeHarness(serverUrl: 'http://x:8080');
    await pumpApp(tester, h);
    await tester.enterText(find.byType(TextField).at(0), 'a@b.co');

    await tester.tap(find.text('FR'));
    await tester.pumpAndSettle();
    expect(find.text('a@b.co'), findsOneWidget);
  });

  testWidgets('the settings screen has the buttons, and they are accessible',
      (tester) async {
    final semantics = tester.ensureSemantics();
    final h = await makeHarness(
        serverUrl: 'http://x:8080', savedSession: validSession());
    await pumpApp(tester, h);
    await openPage(tester, 'Settings');

    await expectLater(tester, meetsGuideline(textContrastGuideline));
    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await tester.tap(find.text('FR'));
    await tester.pumpAndSettle();
    expect(h.settings.language, 'fr');
    semantics.dispose();
  });
}

import 'package:area_mobile/data/areas/area_repository.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

const _area = AreaSummary(
  id: 'a1',
  name: 'Urgent issues',
  enabled: true,
  triggerType: 'github.new_issue',
);

Run _run(String id, String status, List<RunStep> steps) => Run(
    id: id, status: status, createdAt: DateTime(2026, 12, 13), steps: steps);

const _trigger = RunStep(nodeType: 'github.new_issue', status: 'succeeded');
const _discord = RunStep(
  nodeType: 'discord.send_webhook_message',
  status: 'succeeded',
);
const _failedDiscord = RunStep(
  nodeType: 'discord.send_webhook_message',
  status: 'failed',
  errorMessage: 'Discord refused',
);

Future<Harness> _open(WidgetTester tester, {List<AreaSummary>? areas}) async {
  final h = await makeHarness(
      serverUrl: 'http://s:8080', savedSession: validSession());
  h.areas.areas = areas ?? [_area];
  await pumpApp(tester, h);
  return h;
}

void main() {
  test('a failed step makes a succeeded run fail, empty checks are spotted',
      () {
    final failed = _run('1', 'succeeded', [_trigger, _failedDiscord]);
    expect(failed.displayedStatus, 'failed');
    expect(failed.isEmptyCheck, isFalse);
    expect(_run('2', 'succeeded', [_trigger]).isEmptyCheck, isTrue);
    expect(_run('3', 'dead_letter', [_trigger]).displayedStatus, 'failed');
    expect(_run('4', 'queued', []).isEmptyCheck, isFalse);
  });

  testWidgets('lists the automations with their state', (tester) async {
    await _open(tester);
    expect(find.text('Urgent issues'), findsOneWidget);
    expect(find.text('On'), findsOneWidget);
  });

  testWidgets('says so when there is no automation', (tester) async {
    await _open(tester, areas: []);
    expect(find.textContaining('No automation yet'), findsOneWidget);
  });

  testWidgets('a loading error can be retried', (tester) async {
    final h = await makeHarness(
        serverUrl: 'http://s:8080', savedSession: validSession());
    h.areas.listError = const AreaException(AreaFailure.unreachable);
    await pumpApp(tester, h);
    expect(find.textContaining('cannot be reached'), findsOneWidget);

    h.areas
      ..listError = null
      ..areas = [_area];
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();
    expect(find.text('Urgent issues'), findsOneWidget);
  });

  testWidgets('the switch turns an automation off', (tester) async {
    final h = await _open(tester);
    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();
    expect(h.areas.calls, contains('setEnabled a1 false'));
    expect(find.text('Off'), findsOneWidget);
  });

  testWidgets('a refused change moves the switch back', (tester) async {
    final h = await _open(tester);
    h.areas.toggleError = const AreaException(AreaFailure.server);
    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();
    expect(tester.widget<Switch>(find.byType(Switch)).value, isTrue);
    expect(find.textContaining('could not be changed'), findsOneWidget);
    expect(find.textContaining('server had a problem'), findsOneWidget);
  });

  testWidgets('a change without network says the server is unreachable',
      (tester) async {
    final h = await _open(tester);
    h.areas.toggleError = const AreaException(AreaFailure.unreachable);
    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();
    expect(find.textContaining('cannot be reached'), findsOneWidget);
  });

  testWidgets('shows the runs and their steps', (tester) async {
    final h = await _open(tester);
    h.areas.runList = [
      _run('1', 'succeeded', [_trigger]),
      _run('2', 'succeeded', [_trigger, _failedDiscord]),
    ];
    await openWorkflow(tester, 'Urgent issues');
    await tester.tap(find.text('Executions'));
    await tester.pumpAndSettle();
    expect(h.areas.calls, contains('runs a1'));
    expect(find.text('Failed'), findsOneWidget);
    expect(find.textContaining('No new event'), findsOneWidget);

    await tester.tap(find.text('Failed'));
    await tester.pumpAndSettle();
    expect(find.text('Discord message'), findsOneWidget);
    expect(find.textContaining('Discord refused'), findsOneWidget);
  });

  Future<Harness> openRuns(WidgetTester tester) async {
    final h = await _open(tester);
    await openWorkflow(tester, 'Urgent issues');
    await tester.tap(find.text('Executions'));
    await tester.pumpAndSettle();
    return h;
  }

  Future<void> checkNow(WidgetTester tester) async {
    await tester.tap(find.text('Check now'));
    await tester.pumpAndSettle();
  }

  testWidgets('check now follows the run until it is over', (tester) async {
    final h = await openRuns(tester);
    h.areas.nextRun = _run('m1', 'succeeded', [_trigger, _discord]);
    await checkNow(tester);
    expect(h.areas.calls, contains('checkNow a1'));
    expect(find.text('Done: the automation ran.'), findsOneWidget);
    expect(find.text('Succeeded'), findsOneWidget);
  });

  testWidgets('check now says when nothing is new or a step failed',
      (tester) async {
    final h = await openRuns(tester);
    h.areas.nextRun = _run('m1', 'succeeded', [_trigger]);
    await checkNow(tester);
    expect(find.text('No new event found.'), findsOneWidget);

    h.areas.nextRun = _run('m2', 'failed', [_trigger, _failedDiscord]);
    await checkNow(tester);
    expect(find.textContaining('ran and failed'), findsOneWidget);
  });

  testWidgets('check now gives up on a run that stays queued', (tester) async {
    final h = await openRuns(tester);
    h.areas.nextRun = _run('m1', 'queued', []);
    await checkNow(tester);
    expect(find.textContaining('Still running'), findsOneWidget);
  });

  testWidgets('check now reports an unreachable server', (tester) async {
    final h = await openRuns(tester);
    h.areas.checkError = const AreaException(AreaFailure.unreachable);
    await checkNow(tester);
    expect(find.textContaining('cannot be reached'), findsOneWidget);
  });

  testWidgets('the executions screen meets the accessibility guidelines',
      (tester) async {
    final handle = tester.ensureSemantics();
    await openRuns(tester);
    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await expectLater(tester, meetsGuideline(textContrastGuideline));
    handle.dispose();
  });

  testWidgets('the language changes without leaving the executions screen',
      (tester) async {
    final h = await openRuns(tester);
    await tester.tap(find.text('FR'));
    await tester.pumpAndSettle();
    expect(h.settings.language, 'fr');
    expect(find.text('Vérifier maintenant'), findsOneWidget);
    expect(find.text('Urgent issues'), findsOneWidget);
  });

  testWidgets('the list shows the last run', (tester) async {
    await _open(tester, areas: [
      const AreaSummary(
        id: 'a1',
        name: 'Urgent issues',
        enabled: true,
        triggerType: 'github.new_issue',
        lastRunStatus: 'failed',
      ),
    ]);
    expect(find.textContaining('Last run: Failed'), findsOneWidget);
  });

  testWidgets('the list meets the accessibility guidelines', (tester) async {
    final handle = tester.ensureSemantics();
    await _open(tester);
    expect(find.bySemanticsLabel('Enable Urgent issues'), findsOneWidget);
    await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
    await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
    await expectLater(tester, meetsGuideline(textContrastGuideline));
    handle.dispose();
  });
}

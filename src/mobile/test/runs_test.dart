import 'dart:async';

import 'package:area_mobile/data/areas/area_repository.dart';
import 'package:area_mobile/ui/areas/runs_view_model.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

const _area = AreaSummary(
  id: 'a1',
  name: 'Urgent issues',
  enabled: true,
  triggerType: 'github.new_issue',
);

const _trigger = RunStep(nodeType: 'github.new_issue', status: 'succeeded');
const _failedDiscord = RunStep(
  nodeType: 'discord.send_webhook_message',
  status: 'failed',
  errorMessage: 'Discord refused',
);

Run _run(String id, String status, DateTime at, [List<RunStep>? steps]) =>
    Run(id: id, status: status, createdAt: at, steps: steps ?? [_trigger]);

final _morning = DateTime.utc(2026, 12, 13, 8);
final _noon = DateTime.utc(2026, 12, 13, 12);
final _evening = DateTime.utc(2026, 12, 13, 18);

Future<Harness> _openRuns(WidgetTester tester) async {
  final h = await makeHarness(
      serverUrl: 'http://s:8080', savedSession: validSession());
  h.areas.areas = [_area];
  await pumpApp(tester, h);
  return h;
}

/// Opens the executions of the area, without waiting for them to settle.
Future<void> _enter(WidgetTester tester) async {
  await openWorkflow(tester, 'Urgent issues');
  await tester.tap(find.text('Executions'));
  await tester.pump();
  await tester.pump();
}

void main() {
  group('RunsViewModel', () {
    test('puts the newest run first, whatever order the server answers in',
        () async {
      final repo = FakeAreas()
        ..runList = [
          _run('old', 'succeeded', _morning),
          _run('new', 'succeeded', _evening),
          _run('mid', 'succeeded', _noon),
        ];
      final vm = RunsViewModel(repo, 'a1');
      await vm.load();
      expect(vm.items!.map((r) => r.id), ['new', 'mid', 'old']);
      vm.dispose();
    });

    test('keeps the server order between runs created at the same time',
        () async {
      final repo = FakeAreas()
        ..runList = [
          _run('first', 'succeeded', _noon),
          _run('second', 'succeeded', _noon),
        ];
      final vm = RunsViewModel(repo, 'a1');
      await vm.load();
      expect(vm.items!.map((r) => r.id), ['first', 'second']);
      vm.dispose();
    });

    test('a failed load keeps the failure and no items', () async {
      final repo = FakeAreas()
        ..runsError = const AreaException(AreaFailure.server);
      final vm = RunsViewModel(repo, 'a1');
      await vm.load();
      expect(vm.failure, AreaFailure.server);
      expect(vm.items, isNull);
      vm.dispose();
    });

    test('decodes the steps of a run as the server sends them', () {
      final run = Run.fromJson({
        'id': 'r1',
        'status': 'succeeded',
        'createdAt': '2026-12-13T09:10:01+00:00',
        'steps': [
          {
            'nodeType': 'timer.every_x_minutes',
            'status': 'succeeded',
            'errorMessage': null,
          },
          {
            'nodeType': 'ntfy.send_notification',
            'status': 'failed',
            'errorMessage': 'ntfy refused the notification (403).',
          },
        ],
      });
      expect(run.createdAt, DateTime.utc(2026, 12, 13, 9, 10, 1));
      expect(run.steps.map((s) => s.nodeType),
          ['timer.every_x_minutes', 'ntfy.send_notification']);
      expect(
          run.steps.last.errorMessage, 'ntfy refused the notification (403).');
      expect(run.displayedStatus, 'failed');
    });
  });

  group('runs screen', () {
    testWidgets('lists the newest run first', (tester) async {
      final h = await _openRuns(tester);
      h.areas.runList = [
        _run('old', 'failed', _morning),
        _run('new', 'succeeded', _evening, [_trigger, _trigger]),
      ];
      await _enter(tester);
      await tester.pumpAndSettle();
      final newest = tester.getTopLeft(find.text('Succeeded')).dy;
      final oldest = tester.getTopLeft(find.text('Failed')).dy;
      expect(newest, lessThan(oldest));
    });

    testWidgets('shows a loading bar until the runs arrive', (tester) async {
      final h = await _openRuns(tester);
      h.areas.runsGate = Completer<void>();
      await _enter(tester);
      expect(find.byType(LinearProgressIndicator), findsOneWidget);
      expect(find.text('No execution yet.'), findsNothing);

      h.areas.runsGate!.complete();
      await tester.pumpAndSettle();
      expect(find.byType(LinearProgressIndicator), findsNothing);
      expect(find.text('No execution yet.'), findsOneWidget);
    });

    testWidgets('says so when the automation never ran', (tester) async {
      final h = await _openRuns(tester);
      h.areas.runList = [];
      await _enter(tester);
      await tester.pumpAndSettle();
      expect(find.text('No execution yet.'), findsOneWidget);
      expect(find.text('Retry'), findsNothing);
    });

    testWidgets('a failed load says why and can be retried', (tester) async {
      final h = await _openRuns(tester);
      h.areas.runsError = const AreaException(AreaFailure.unreachable);
      await _enter(tester);
      await tester.pumpAndSettle();
      expect(find.textContaining('cannot be reached'), findsOneWidget);
      expect(find.text('Retry'), findsOneWidget);

      h.areas
        ..runsError = null
        ..runList = [
          _run('r1', 'failed', _noon, [_trigger, _failedDiscord])
        ];
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(find.textContaining('cannot be reached'), findsNothing);
      expect(find.text('Failed'), findsOneWidget);
    });

    testWidgets('opening a run shows each node and what went wrong',
        (tester) async {
      final h = await _openRuns(tester);
      h.areas.runList = [
        _run('r1', 'succeeded', _noon, [_trigger, _failedDiscord]),
      ];
      await _enter(tester);
      await tester.pumpAndSettle();
      expect(find.text('Discord message'), findsNothing);
      await tester.tap(find.text('Failed'));
      await tester.pumpAndSettle();
      expect(find.text('GitHub: new issue'), findsOneWidget);
      expect(find.text('Discord message'), findsOneWidget);
      expect(find.textContaining('Discord refused'), findsOneWidget);
    });

    testWidgets('the interactive elements are named after what they do',
        (tester) async {
      final handle = tester.ensureSemantics();
      final h = await _openRuns(tester);
      h.areas.runList = [
        _run('r1', 'succeeded', _noon, [_trigger, _failedDiscord]),
      ];
      await _enter(tester);
      await tester.pumpAndSettle();

      expect(
        find.bySemanticsLabel(RegExp(r'^Execution Failed, .+, 2 steps')),
        findsOneWidget,
      );
      expect(
        find.bySemanticsLabel(
            'Run this automation now and check for new events'),
        findsOneWidget,
      );
      handle.dispose();
    });

    testWidgets('the retry button is named after what it does', (tester) async {
      final handle = tester.ensureSemantics();
      final h = await _openRuns(tester);
      h.areas.runsError = const AreaException(AreaFailure.server);
      await _enter(tester);
      await tester.pumpAndSettle();
      expect(find.bySemanticsLabel('Retry loading the list'), findsOneWidget);
      handle.dispose();
    });
  });
}

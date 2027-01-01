import 'package:area_mobile/data/areas/area_repository.dart';
import 'package:area_mobile/ui/areas/runs_view.dart';
import 'package:area_mobile/ui/workflows/workflow_filter.dart';
import 'package:area_mobile/ui/workflows/workflow_view.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'test_helpers.dart';

AreaSummary _area(String id, String name, {bool on = true, String? last}) =>
    AreaSummary(
      id: id,
      name: name,
      enabled: on,
      triggerType: 'github.new_issue',
      lastRunStatus: last,
    );

final _areas = [
  _area('a1', 'Urgent issues', last: 'succeeded'),
  _area('a2', 'Morning mail', on: false, last: 'failed'),
  _area('a3', 'Night report', last: 'dead_letter'),
  _area('a4', 'Old issues', on: false),
];

const _detail = AreaDetail(
  id: 'a1',
  name: 'Urgent issues',
  enabled: true,
  triggerType: 'github.new_pull_request',
  steps: ['notion.create_page'],
  condition: AreaCondition(
    left: '{{ trigger.author }}',
    comparison: 'equals',
    right: 'alice',
  ),
  thenActions: ['discord.send_webhook_message', 'ntfy.send_notification'],
  elseActions: ['gmail.send_email', 'github.comment_issue'],
);

Future<Harness> _open(WidgetTester tester, {AreaDetail? detail}) async {
  useTallScreen(tester);
  final h = await makeHarness(
      serverUrl: 'http://s:8080', savedSession: validSession());
  h.areas
    ..areas = _areas
    ..areaDetail = detail;
  await pumpApp(tester, h);
  return h;
}

/// The names of [_areas] on the screen.
List<String> _shown() => [
      for (final area in _areas)
        if (find.text(area.name).evaluate().isNotEmpty) area.name,
    ];

void main() {
  group('filterWorkflows', () {
    List<String> ids(WorkflowState state, [String query = '']) => [
          for (final a in filterWorkflows(_areas, query: query, state: state))
            a.id,
        ];

    test('each state keeps its automations, in the same order', () {
      expect(ids(WorkflowState.all), ['a1', 'a2', 'a3', 'a4']);
      expect(ids(WorkflowState.active), ['a1', 'a3']);
      expect(ids(WorkflowState.paused), ['a2', 'a4']);
    });

    test('failing means the last run is failed or dead_letter', () {
      const statuses = [
        null,
        'queued',
        'running',
        'waiting_retry',
        'succeeded',
        'failed',
        'dead_letter',
      ];
      final areas = [
        for (final status in statuses) _area('$status', 'x', last: status),
      ];
      final failing = filterWorkflows(areas, state: WorkflowState.failing);
      expect(failing.map((a) => a.lastRunStatus), ['failed', 'dead_letter']);
    });

    test('the search ignores the case and the spaces around', () {
      expect(ids(WorkflowState.all, '  ISSUES '), ['a1', 'a4']);
      expect(ids(WorkflowState.all, 'nothing'), isEmpty);
    });

    test('the search and the state apply together', () {
      expect(ids(WorkflowState.paused, 'issues'), ['a4']);
    });
  });

  group('the list', () {
    testWidgets('the search narrows it, and says when nothing is left',
        (tester) async {
      await _open(tester);
      expect(_shown(), hasLength(4));

      await tester.enterText(find.byType(TextField), 'issues');
      await tester.pumpAndSettle();
      expect(_shown(), ['Urgent issues', 'Old issues']);

      await tester.enterText(find.byType(TextField), 'zzz');
      await tester.pumpAndSettle();
      expect(_shown(), isEmpty);
      expect(find.text('No automation matches.'), findsOneWidget);
    });

    const filters = [
      ('Active', ['Urgent issues', 'Night report']),
      ('Paused', ['Morning mail', 'Old issues']),
      ('Failing', ['Morning mail', 'Night report']),
    ];
    for (final (label, names) in filters) {
      testWidgets('the filter $label keeps the right rows', (tester) async {
        await _open(tester);
        await tester.tap(find.widgetWithText(ChoiceChip, label));
        await tester.pumpAndSettle();
        expect(_shown(), names);

        await tester.tap(find.widgetWithText(ChoiceChip, 'All'));
        await tester.pumpAndSettle();
        expect(_shown(), hasLength(4));
      });
    }

    testWidgets('a refresh keeps the search', (tester) async {
      await _open(tester);
      await tester.enterText(find.byType(TextField), 'mail');
      await tester.tap(find.byIcon(Icons.refresh));
      await tester.pumpAndSettle();
      expect(find.text('mail'), findsOneWidget);
      expect(_shown(), ['Morning mail']);
    });
  });

  test('reads the workflow of an automation as the server sends it', () {
    final detail = AreaDetail.fromJson({
      'id': 'a1',
      'name': 'Prs',
      'enabled': true,
      'definition': {
        'schemaVersion': 1,
        'trigger': {'id': 'trigger', 'type': 'github.new_issue', 'params': {}},
        'steps': <dynamic>[],
        'condition': {
          'id': 'c',
          'type': 'core.condition',
          'params': {
            'left': '{{ trigger.number }}',
            'operator': 'greater_than',
            'right': 10,
          },
        },
        'then': [
          {'id': 'n1', 'type': 'ntfy.send_notification', 'params': {}},
          {'id': 'n2', 'type': 'gmail.send_email', 'params': {}},
        ],
        'else': <dynamic>[],
      },
    });
    expect(detail.triggerType, 'github.new_issue');
    expect(detail.condition!.comparison, 'greater_than');
    expect(detail.condition!.right, '10');
    expect(
        detail.thenActions, ['ntfy.send_notification', 'gmail.send_email']);
    expect(detail.elseActions, isEmpty);
  });

  test('a workflow without a condition has no then and no else', () {
    final detail = AreaDetail.fromJson({
      'id': 'a1',
      'name': 'Ticks',
      'enabled': false,
      'definition': {
        'schemaVersion': 1,
        'trigger': {'id': 'trigger', 'type': 'timer.every_day_at'},
        'steps': [
          {'id': 'n1', 'type': 'ntfy.send_notification'},
        ],
      },
    });
    expect(detail.condition, isNull);
    expect(detail.steps, ['ntfy.send_notification']);
    expect(detail.thenActions, isEmpty);
  });

  group('the read-only view', () {
    testWidgets('shows trigger, condition, then and else in order',
        (tester) async {
      final h = await _open(tester, detail: _detail);
      await openWorkflow(tester, 'Urgent issues');
      expect(find.byType(WorkflowView), findsOneWidget);
      expect(h.areas.calls, contains('detail a1'));

      const expected = [
        'Trigger',
        'GitHub: new pull request',
        'Always',
        'Notion page',
        'Condition',
        'trigger.author equals alice',
        'Then',
        'Discord message',
        'ntfy notification',
        'Else',
        'Gmail email',
        'GitHub comment',
      ];
      var above = 0.0;
      for (final text in expected) {
        expect(find.text(text), findsOneWidget, reason: text);
        final top = tester.getTopLeft(find.text(text)).dy;
        expect(top, greaterThan(above), reason: '$text is out of order');
        above = top;
      }
    });

    testWidgets('has nothing to create, edit or delete', (tester) async {
      final h = await _open(tester, detail: _detail);
      await openWorkflow(tester, 'Urgent issues');
      expect(find.byType(WorkflowView), findsOneWidget);

      for (final type in [
        EditableText,
        FloatingActionButton,
        Switch,
        Checkbox,
        Dismissible,
      ]) {
        expect(find.byType(type), findsNothing, reason: '$type');
      }
      expect(
        find.textContaining(
          RegExp('edit|delete|remove|create|rename|save', caseSensitive: false),
        ),
        findsNothing,
      );

      // Every button there is: back, refresh, run and executions.
      expect(find.byType(IconButton), findsNWidgets(2));
      expect(find.byType(BackButton), findsOneWidget);
      expect(find.byTooltip('Refresh'), findsOneWidget);
      expect(find.bySubtype<ButtonStyleButton>(), findsNWidgets(4));
      expect(find.text('Run now'), findsOneWidget);
      expect(find.text('Executions'), findsOneWidget);
      expect(h.areas.calls, ['list', 'detail a1']);
    });

    testWidgets('a failed load can be retried', (tester) async {
      final h = await _open(tester, detail: _detail);
      h.areas.detailError = const AreaException(AreaFailure.unreachable);
      await openWorkflow(tester, 'Urgent issues');
      expect(find.textContaining('cannot be reached'), findsOneWidget);

      h.areas.detailError = null;
      await tester.tap(find.text('Retry'));
      await tester.pumpAndSettle();
      expect(find.text('Trigger'), findsOneWidget);
    });

    // The run details screen will take the place of the executions here.
    testWidgets('run now asks for a run, then opens the executions',
        (tester) async {
      final h = await _open(tester, detail: _detail);
      h.areas.nextRun = Run(
        id: 'm1',
        status: 'queued',
        createdAt: DateTime(2026, 12, 13),
        steps: const [],
      );
      await openWorkflow(tester, 'Urgent issues');
      await tester.tap(find.text('Run now'));
      await tester.pumpAndSettle();
      expect(h.areas.calls, containsAllInOrder(['checkNow a1', 'runs a1']));
      expect(find.byType(RunsView), findsOneWidget);
    });

    testWidgets('a refused run says why and stays there', (tester) async {
      final h = await _open(tester, detail: _detail);
      h.areas.checkError = const AreaException(AreaFailure.unreachable);
      await openWorkflow(tester, 'Urgent issues');
      await tester.tap(find.text('Run now'));
      await tester.pumpAndSettle();
      expect(find.textContaining('cannot be reached'), findsOneWidget);
      expect(find.byType(RunsView), findsNothing);
    });

    testWidgets('meets the accessibility guidelines', (tester) async {
      final handle = tester.ensureSemantics();
      await _open(tester, detail: _detail);
      await openWorkflow(tester, 'Urgent issues');
      await expectLater(tester, meetsGuideline(androidTapTargetGuideline));
      await expectLater(tester, meetsGuideline(labeledTapTargetGuideline));
      await expectLater(tester, meetsGuideline(textContrastGuideline));
      handle.dispose();
    });
  });
}

import 'package:dio/dio.dart';

/// One automation as listed by `GET /areas`.
class AreaSummary {
  const AreaSummary({
    required this.id,
    required this.name,
    required this.enabled,
    required this.triggerType,
    this.lastRunStatus,
  });

  factory AreaSummary.fromJson(Map<String, dynamic> json) => AreaSummary(
        id: json['id'] as String,
        name: json['name'] as String,
        enabled: json['enabled'] as bool,
        triggerType: json['triggerType'] as String,
        lastRunStatus: json['lastRunStatus'] as String?,
      );

  final String id;
  final String name;
  final bool enabled;
  final String triggerType;

  /// Null while the automation has no run.
  final String? lastRunStatus;

  AreaSummary copyWith({bool? enabled}) => AreaSummary(
        id: id,
        name: name,
        enabled: enabled ?? this.enabled,
        triggerType: triggerType,
        lastRunStatus: lastRunStatus,
      );
}

/// The test of a workflow: [left] is a reference such as `{{ trigger.author }}`.
class AreaCondition {
  const AreaCondition({
    required this.left,
    required this.comparison,
    this.right,
  });

  factory AreaCondition.fromJson(Map<String, dynamic> json) {
    final params = json['params'] as Map<String, dynamic>;
    return AreaCondition(
      left: params['left'] as String,
      comparison: params['operator'] as String,
      // A text, a number or a boolean.
      right: params['right']?.toString(),
    );
  }

  final String left;
  final String comparison;

  /// Null for the comparisons that take no value, such as `is_empty`.
  final String? right;
}

/// One automation as read by `GET /areas/{id}`: what it does, by node type.
class AreaDetail {
  const AreaDetail({
    required this.id,
    required this.name,
    required this.enabled,
    required this.triggerType,
    this.steps = const [],
    this.condition,
    this.thenActions = const [],
    this.elseActions = const [],
  });

  factory AreaDetail.fromJson(Map<String, dynamic> json) {
    final definition = json['definition'] as Map<String, dynamic>;
    final condition = definition['condition'] as Map<String, dynamic>?;
    return AreaDetail(
      id: json['id'] as String,
      name: json['name'] as String,
      enabled: json['enabled'] as bool,
      triggerType:
          (definition['trigger'] as Map<String, dynamic>)['type'] as String,
      steps: _nodeTypes(definition['steps']),
      condition: condition == null ? null : AreaCondition.fromJson(condition),
      thenActions: _nodeTypes(definition['then']),
      elseActions: _nodeTypes(definition['else']),
    );
  }

  /// `then` and `else` are absent when the workflow has no condition.
  static List<String> _nodeTypes(dynamic nodes) => [
        for (final node in nodes as List<dynamic>? ?? const [])
          (node as Map<String, dynamic>)['type'] as String,
      ];

  final String id;
  final String name;
  final bool enabled;
  final String triggerType;

  /// The reactions that always run, before the condition is tested.
  final List<String> steps;

  final AreaCondition? condition;
  final List<String> thenActions;
  final List<String> elseActions;
}

/// One node executed during a run.
class RunStep {
  const RunStep({
    required this.nodeType,
    required this.status,
    this.errorMessage,
  });

  factory RunStep.fromJson(Map<String, dynamic> json) => RunStep(
        nodeType: json['nodeType'] as String,
        status: json['status'] as String,
        errorMessage: json['errorMessage'] as String?,
      );

  final String nodeType;
  final String status;
  final String? errorMessage;
}

/// One execution of an automation.
class Run {
  const Run({
    required this.id,
    required this.status,
    required this.createdAt,
    required this.steps,
  });

  factory Run.fromJson(Map<String, dynamic> json) => Run(
        id: json['id'] as String,
        status: json['status'] as String,
        createdAt: DateTime.parse(json['createdAt'] as String),
        steps: [
          for (final step in json['steps'] as List<dynamic>)
            RunStep.fromJson(step as Map<String, dynamic>),
        ],
      );

  final String id;
  final String status;
  final DateTime createdAt;
  final List<RunStep> steps;

  /// Same rule as the web client: a run is "succeeded" while its reactions are
  /// still going, so a failed one may only show in the steps.
  String get displayedStatus {
    if (status == 'dead_letter') return 'failed';
    if (status == 'succeeded' && steps.any((s) => s.status == 'failed')) {
      return 'failed';
    }
    return status;
  }

  /// Only the trigger ran, and it succeeded: nothing new happened. The server
  /// keeps such a run when it was asked for by hand.
  bool get isEmptyCheck =>
      status == 'succeeded' &&
      steps.length == 1 &&
      steps.single.status == 'succeeded';
}

enum AreaFailure { unreachable, server, unknown }

class AreaException implements Exception {
  const AreaException(this.failure);
  final AreaFailure failure;
}

abstract class AreaRepository {
  Future<List<AreaSummary>> list();

  /// One automation with its workflow.
  Future<AreaDetail> detail(String areaId);

  Future<void> setEnabled(String areaId, bool enabled);

  /// Latest runs, newest first.
  Future<List<Run>> runs(String areaId);

  /// Asks the server to check for new events now. Returns the id of the run.
  Future<String> checkNow(String areaId);
}

/// Calls the `/areas` routes. The client it receives adds the token and logs
/// the user out on 401.
class HttpAreaRepository implements AreaRepository {
  HttpAreaRepository(this._dio);

  final Dio _dio;

  /// The most the server returns: empty checks take most of the places.
  static const _runLimit = 50;

  @override
  Future<List<AreaSummary>> list() => _guard(() async {
        final res = await _dio.get<List<dynamic>>('/areas');
        return [
          for (final item in res.data!)
            AreaSummary.fromJson(item as Map<String, dynamic>),
        ];
      });

  @override
  Future<AreaDetail> detail(String areaId) => _guard(() async {
        final res = await _dio.get<Map<String, dynamic>>('/areas/$areaId');
        return AreaDetail.fromJson(res.data!);
      });

  @override
  Future<void> setEnabled(String areaId, bool enabled) => _guard(() async {
        await _dio.patch<dynamic>('/areas/$areaId', data: {'enabled': enabled});
      });

  @override
  Future<List<Run>> runs(String areaId) => _guard(() async {
        final res = await _dio.get<List<dynamic>>(
          '/areas/$areaId/runs',
          queryParameters: {'limit': _runLimit},
        );
        return [
          for (final item in res.data!)
            Run.fromJson(item as Map<String, dynamic>),
        ];
      });

  @override
  Future<String> checkNow(String areaId) => _guard(() async {
        final res =
            await _dio.post<Map<String, dynamic>>('/areas/$areaId/runs');
        return res.data!['id'] as String;
      });

  Future<T> _guard<T>(Future<T> Function() call) async {
    try {
      return await call();
    } on DioException catch (e) {
      final status = e.response?.statusCode;
      if (status == null) throw const AreaException(AreaFailure.unreachable);
      throw AreaException(
          status >= 500 ? AreaFailure.server : AreaFailure.unknown);
    }
  }
}

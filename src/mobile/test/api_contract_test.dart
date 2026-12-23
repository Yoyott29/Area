import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

// The client paths are read from lib/ itself (not from a list kept here) so
// that a path edited in a repository is checked without touching this test and
// the repositories stay unchanged.
//
// `flutter test` runs from src/mobile, where the contract sits two levels up.
const _contractFile = '../server/openapi/area.json';
const _sourceDir = 'lib';

const _httpMethods = {
  'GET',
  'POST',
  'PUT',
  'PATCH',
  'DELETE',
  'HEAD',
  'OPTIONS',
};

/// One request the client builds: its HTTP method and its path template, where
/// every interpolated value has become `{}`.
class ClientCall {
  const ClientCall(this.method, this.template, this.origin);

  final String method;
  final String template;

  /// The file the call was found in, for the failure message.
  final String origin;

  @override
  String toString() => '$method $template ($origin)';
}

final _interpolation = RegExp(r'\$\{[^}]*\}|\$\w+');
final _contractParam = RegExp(r'\{[^}/]*\}');

/// `/areas/$id/runs?limit=3` -> `/areas/{}/runs`.
String clientTemplate(String path) {
  final withoutQuery = path.split('?').first;
  return withoutQuery.replaceAll(_interpolation, '{}');
}

/// `/areas/{id}/runs` -> `/areas/{}/runs`.
String contractTemplate(String path) => path.replaceAll(_contractParam, '{}');

/// What the contract publishes: path template -> declared methods.
Map<String, Set<String>> readContract(String json) {
  final paths = (jsonDecode(json) as Map<String, dynamic>)['paths'] as Map;
  return {
    for (final entry in paths.entries)
      contractTemplate(entry.key as String): {
        for (final key in (entry.value as Map).keys)
          if (_httpMethods.contains((key as String).toUpperCase()))
            key.toUpperCase(),
      },
  };
}

/// A call matches when a contract path has the same segments, where an id
/// placeholder only stands for a contract parameter and a word only for the
/// same word, and that path declares the method.
bool isDeclared(Map<String, Set<String>> contract, ClientCall call) =>
    contract[call.template]?.contains(call.method) ?? false;

final _dioCall = RegExp(
  r'\b_dio\s*\.\s*(getUri|get|post|put|patch|delete)\s*(?:<[^()]*>)?\s*\(\s*([^,)]*)',
);
final _literalArg = RegExp(r'''^(?:[\w.]+\.resolve\()?(["'])(.*)\1$''');

/// Finds every `_dio.<verb>(...)` call of [source]. The first argument must be
/// a string literal (optionally wrapped in `resolve(...)`), or a variable that
/// a private `_<verb>('literal', ...)` helper of the same file receives.
/// Anything else throws, so a call the test cannot read never goes unchecked.
List<ClientCall> clientCalls(String source, String origin) {
  final calls = <ClientCall>[];
  for (final match in _dioCall.allMatches(source)) {
    final verb = match.group(1)!;
    final method = (verb == 'getUri' ? 'get' : verb).toUpperCase();
    final arg = match.group(2)!.trim();

    final literal = _literalArg.firstMatch(arg);
    if (literal != null) {
      calls.add(ClientCall(method, clientTemplate(literal.group(2)!), origin));
      continue;
    }

    if (RegExp(r'^\w+$').hasMatch(arg)) {
      final helper = RegExp(
        '\\b_${method.toLowerCase()}\\s*\\(\\s*(["\'])(.*?)\\1',
      );
      final viaHelper = helper.allMatches(source).toList();
      if (viaHelper.isNotEmpty) {
        for (final call in viaHelper) {
          calls.add(ClientCall(method, clientTemplate(call.group(2)!), origin));
        }
        continue;
      }
    }

    throw StateError('$origin: cannot read the path of `${match.group(0)}`; '
        'use a string literal or teach this test the new form');
  }
  return calls;
}

List<ClientCall> clientCallsOfLib() {
  final files = Directory(_sourceDir)
      .listSync(recursive: true)
      .whereType<File>()
      .where((f) => f.path.endsWith('.dart'))
      .toList()
    ..sort((a, b) => a.path.compareTo(b.path));
  return [
    for (final file in files)
      ...clientCalls(file.readAsStringSync(), file.path),
  ];
}

void main() {
  group('path matching', () {
    final contract = readContract('''
      {"paths": {
        "/areas": {"get": {}, "post": {}},
        "/areas/{id}": {"get": {}, "patch": {}, "parameters": []},
        "/areas/{id}/runs": {"get": {}, "post": {}}
      }}
    ''');

    ClientCall call(String method, String path) =>
        ClientCall(method, clientTemplate(path), 'test');

    test('any id shape matches a contract parameter', () {
      expect(isDeclared(contract, call('GET', r'/areas/$areaId/runs')), isTrue);
      expect(
          isDeclared(contract, call('GET', r'/areas/${area.id}/runs')), isTrue);
      expect(isDeclared(contract, call('POST', r'/areas/$x/runs?limit=3')),
          isTrue);
      expect(isDeclared(contract, call('PATCH', r'/areas/$id')), isTrue);
    });

    test('a wrong word does not match', () {
      expect(isDeclared(contract, call('GET', r'/areas/$id/run')), isFalse);
      expect(isDeclared(contract, call('GET', r'/area/$id/runs')), isFalse);
      expect(isDeclared(contract, call('GET', '/areas/runs')), isFalse);
      expect(
          isDeclared(contract, call('GET', r'/areas/$id/runs/extra')), isFalse);
    });

    test('a method the contract does not declare does not match', () {
      expect(isDeclared(contract, call('POST', r'/areas/$id')), isFalse);
      expect(isDeclared(contract, call('PATCH', '/areas')), isFalse);
      expect(
          isDeclared(contract, call('GET', r'/areas/$id/parameters')), isFalse);
    });
  });

  group('client path extraction', () {
    test('reads literals, interpolations and the resolve form', () {
      const source = r'''
        await _dio.get<List<dynamic>>('/areas');
        await _dio.patch<dynamic>('/areas/$areaId', data: {});
        await _dio.post<Map<String, dynamic>>('/areas/${a.id}/runs');
        await _dio.getUri<dynamic>(baseUrl.resolve('/about.json'));
      ''';
      expect(clientCalls(source, 'f').map((c) => '${c.method} ${c.template}'), [
        'GET /areas',
        'PATCH /areas/{}',
        'POST /areas/{}/runs',
        'GET /about.json',
      ]);
    });

    test('follows a private helper that receives the path', () {
      const source = r'''
        await _post('/auth/register', a, b);
        await _post('/auth/login', a, b);
        Future<dynamic> _post(String path, String a, String b) async {
          return _dio.post<dynamic>(
            path,
            data: {},
          );
        }
      ''';
      expect(clientCalls(source, 'f').map((c) => '${c.method} ${c.template}'), [
        'POST /auth/register',
        'POST /auth/login',
      ]);
    });

    test('refuses a path it cannot read', () {
      expect(
          () => clientCalls('_dio.get(buildPath(1));', 'f'), throwsStateError);
      expect(() => clientCalls('_dio.get(path);', 'f'), throwsStateError);
    });
  });

  group('the phone only calls routes the contract publishes', () {
    final contractPath = File(_contractFile);
    final calls = clientCallsOfLib();

    test('the client calls were found', () {
      expect(calls, isNotEmpty);
      final origins = calls.map((c) => c.origin).join('\n');
      expect(origins, contains('area_repository.dart'));
      expect(origins, contains('auth_repository.dart'));
      expect(origins, contains('server_probe.dart'));
    });

    test('the contract is readable from src/mobile', () {
      expect(contractPath.existsSync(), isTrue,
          reason: '$_contractFile not found from ${Directory.current.path}');
    });

    final contract = contractPath.existsSync()
        ? readContract(contractPath.readAsStringSync())
        : <String, Set<String>>{};

    for (final call in calls) {
      test('${call.method} ${call.template} is declared', () {
        final declared = contract[call.template];
        expect(declared, isNotNull,
            reason: '${call.origin}: the contract has no path matching '
                '${call.template}');
        expect(declared, contains(call.method),
            reason: '${call.origin}: the contract declares ${call.template} '
                'only for ${declared!.join(', ')}, not ${call.method}');
      });
    }
  });
}

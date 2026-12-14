import 'package:dio/dio.dart';

enum ProbeResult { ok, unreachable, notAreaServer }

/// Checks that an address points to an AREA server.
abstract class ServerProbe {
  Future<ProbeResult> check(Uri baseUrl);
}

/// Calls the public `GET /about.json` endpoint of the server.
class HttpServerProbe implements ServerProbe {
  HttpServerProbe([Dio? dio])
      : _dio = dio ??
            Dio(BaseOptions(
              connectTimeout: const Duration(seconds: 5),
              receiveTimeout: const Duration(seconds: 5),
            ));

  final Dio _dio;

  @override
  Future<ProbeResult> check(Uri baseUrl) async {
    try {
      final res = await _dio.getUri<dynamic>(baseUrl.resolve('/about.json'));
      final data = res.data;
      if (res.statusCode == 200 && data is Map && data['server'] is Map) {
        return ProbeResult.ok;
      }
      return ProbeResult.notAreaServer;
    } on DioException catch (e) {
      // The host answered but with an error page: not an AREA server.
      return e.response != null
          ? ProbeResult.notAreaServer
          : ProbeResult.unreachable;
    }
  }
}

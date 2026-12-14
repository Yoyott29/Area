import 'package:flutter/foundation.dart';

import '../../data/auth/auth_repository.dart';
import '../../data/storage/session_store.dart';

enum AuthStatus { idle, submitting, success, failure }

/// State and rules shared by the login and the register screens.
abstract class AuthFormViewModel extends ChangeNotifier {
  AuthFormViewModel({required this.auth, required this.session});

  final AuthRepository auth;
  final SessionStore session;

  AuthStatus status = AuthStatus.idle;
  AuthFailure? failure;

  /// Checked before any network call.
  bool emailInvalid = false;
  bool passwordMissing = false;

  /// Code of the first problem the server found in a field (HTTP 400), empty if
  /// it gave none, null if it accepted the field.
  String? emailCode;
  String? passwordCode;

  /// Good enough to catch typos; the server stays the judge.
  static final _emailPattern = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  static bool isValidEmail(String email) => _emailPattern.hasMatch(email);

  /// Logs in or registers (and logs in) with already validated values.
  @protected
  Future<void> perform(String email, String password);

  static String? _firstCode(AuthException e, String field) {
    final codes = e.fieldCodes[field];
    if (codes == null) return null;
    return codes.firstOrNull ?? '';
  }

  Future<void> submit(String email, String password) async {
    if (status == AuthStatus.submitting) return;
    final trimmed = email.trim();
    emailInvalid = !isValidEmail(trimmed);
    passwordMissing = password.isEmpty;
    failure = null;
    emailCode = null;
    passwordCode = null;
    if (emailInvalid || passwordMissing) {
      status = AuthStatus.idle;
      notifyListeners();
      return;
    }
    status = AuthStatus.submitting;
    notifyListeners();
    try {
      await perform(trimmed, password);
      status = AuthStatus.success;
    } on AuthException catch (e) {
      failure = e.failure;
      emailCode = _firstCode(e, 'email');
      passwordCode = _firstCode(e, 'password');
      status = AuthStatus.failure;
    } catch (_) {
      failure = AuthFailure.unknown;
      status = AuthStatus.failure;
    }
    notifyListeners();
  }
}

class LoginViewModel extends AuthFormViewModel {
  LoginViewModel({required super.auth, required super.session});

  @override
  Future<void> perform(String email, String password) async {
    await session.save(await auth.login(email, password));
  }
}

class RegisterViewModel extends AuthFormViewModel {
  RegisterViewModel({required super.auth, required super.session});

  /// Creates the account, then logs in with the same credentials.
  @override
  Future<void> perform(String email, String password) async {
    await auth.register(email, password);
    await session.save(await auth.login(email, password));
  }
}

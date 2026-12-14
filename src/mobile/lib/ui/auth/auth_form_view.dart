import 'package:flutter/material.dart';

import '../../data/auth/auth_repository.dart';
import '../../l10n/app_localizations.dart';
import '../widgets/brand.dart';
import '../widgets/language_switcher.dart';
import 'auth_form_view_model.dart';

/// The e-mail + password form used by both the login and the register screens.
class AuthFormView extends StatefulWidget {
  const AuthFormView({
    super.key,
    required this.viewModel,
    required this.title,
    required this.submitLabel,
    required this.newPassword,
    required this.links,
  });

  final AuthFormViewModel viewModel;
  final String title;
  final String submitLabel;

  /// Register: the password manager should suggest a new password.
  final bool newPassword;

  /// Buttons under the form (switch screen, change server).
  final List<Widget> links;

  @override
  State<AuthFormView> createState() => _AuthFormViewState();
}

class _AuthFormViewState extends State<AuthFormView> {
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _hidePassword = true;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  void _submit() => widget.viewModel.submit(_email.text, _password.text);

  String? _emailError(AppLocalizations l10n, AuthFormViewModel vm) {
    if (vm.emailInvalid) return l10n.errorInvalidEmail;
    if (vm.failure == AuthFailure.emailTaken) return l10n.errorEmailTaken;
    return _refused(l10n, vm.emailCode);
  }

  String? _passwordError(AppLocalizations l10n, AuthFormViewModel vm) {
    if (vm.passwordMissing) return l10n.errorPasswordRequired;
    return _refused(l10n, vm.passwordCode);
  }

  /// The app's own words for a server error code.
  String? _refused(AppLocalizations l10n, String? code) => switch (code) {
        null => null,
        'bad_format' => l10n.errorInvalidEmail,
        'password_length' => l10n.errorPasswordLength,
        _ => l10n.errorValueRefused,
      };

  /// Problems that belong to no field. Field problems are shown under their field.
  String? _generalError(AppLocalizations l10n, AuthFormViewModel vm) =>
      switch (vm.failure) {
        AuthFailure.invalidCredentials => l10n.errorInvalidCredentials,
        AuthFailure.unreachable => l10n.errorUnreachable,
        AuthFailure.server => l10n.errorServer,
        AuthFailure.unknown => l10n.errorUnknown,
        AuthFailure.validation =>
          vm.emailCode == null && vm.passwordCode == null
              ? l10n.errorUnknown
              : null,
        _ => null,
      };

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(widget.title)),
      body: ListenableBuilder(
        listenable: widget.viewModel,
        builder: (context, _) {
          final vm = widget.viewModel;
          final submitting = vm.status == AuthStatus.submitting;
          final general = _generalError(l10n, vm);
          return AutofillGroup(
            child: ListView(
              padding: const EdgeInsets.all(16),
              children: [
                const Brand(),
                const LanguageSwitcher(),
                const SizedBox(height: 16),
                TextField(
                  controller: _email,
                  enabled: !submitting,
                  keyboardType: TextInputType.emailAddress,
                  textInputAction: TextInputAction.next,
                  autofillHints: const [AutofillHints.email],
                  autocorrect: false,
                  decoration: InputDecoration(
                    labelText: l10n.emailLabel,
                    errorText: _emailError(l10n, vm),
                    errorMaxLines: 3,
                  ),
                ),
                const SizedBox(height: 16),
                TextField(
                  controller: _password,
                  enabled: !submitting,
                  obscureText: _hidePassword,
                  textInputAction: TextInputAction.done,
                  autofillHints: [
                    widget.newPassword
                        ? AutofillHints.newPassword
                        : AutofillHints.password,
                  ],
                  onSubmitted: (_) => _submit(),
                  decoration: InputDecoration(
                    labelText: l10n.passwordLabel,
                    errorText: _passwordError(l10n, vm),
                    errorMaxLines: 3,
                    suffixIcon: IconButton(
                      tooltip:
                          _hidePassword ? l10n.showPassword : l10n.hidePassword,
                      icon: Icon(
                        _hidePassword ? Icons.visibility : Icons.visibility_off,
                      ),
                      onPressed: () =>
                          setState(() => _hidePassword = !_hidePassword),
                    ),
                  ),
                ),
                if (general != null)
                  Padding(
                    padding: const EdgeInsets.only(top: 16),
                    // liveRegion: TalkBack reads the message as soon as it appears.
                    child: Semantics(
                      liveRegion: true,
                      child: Text(
                        general,
                        style: TextStyle(
                          color: Theme.of(context).colorScheme.error,
                        ),
                      ),
                    ),
                  ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: submitting ? null : _submit,
                  child: Text(widget.submitLabel),
                ),
                if (submitting)
                  Padding(
                    padding: const EdgeInsets.only(top: 16),
                    child: Semantics(
                      liveRegion: true,
                      child: Row(
                        children: [
                          const SizedBox(
                            width: 20,
                            height: 20,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          ),
                          const SizedBox(width: 12),
                          Text(l10n.pleaseWait),
                        ],
                      ),
                    ),
                  ),
                const SizedBox(height: 16),
                ...widget.links,
              ],
            ),
          );
        },
      ),
    );
  }
}

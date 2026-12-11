import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../l10n/app_localizations.dart';
import 'auth_form_view.dart';
import 'auth_form_view_model.dart';

class LoginView extends StatelessWidget {
  const LoginView({super.key, required this.viewModel});

  final LoginViewModel viewModel;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return AuthFormView(
      viewModel: viewModel,
      title: l10n.loginTitle,
      submitLabel: l10n.loginButton,
      newPassword: false,
      links: [
        TextButton(
          onPressed: () => context.go('/register'),
          child: Text(l10n.goToRegister),
        ),
        TextButton(
          onPressed: () => context.go('/server'),
          child: Text(l10n.changeServer),
        ),
      ],
    );
  }
}

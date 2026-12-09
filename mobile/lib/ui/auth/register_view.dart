import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../l10n/app_localizations.dart';
import 'auth_form_view.dart';
import 'auth_form_view_model.dart';

class RegisterView extends StatelessWidget {
  const RegisterView({super.key, required this.viewModel});

  final RegisterViewModel viewModel;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return AuthFormView(
      viewModel: viewModel,
      title: l10n.registerTitle,
      submitLabel: l10n.registerButton,
      newPassword: true,
      links: [
        TextButton(
          onPressed: () => context.go('/login'),
          child: Text(l10n.goToLogin),
        ),
        TextButton(
          onPressed: () => context.go('/server'),
          child: Text(l10n.changeServer),
        ),
      ],
    );
  }
}

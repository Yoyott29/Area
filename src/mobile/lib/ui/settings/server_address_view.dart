import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../l10n/app_localizations.dart';
import '../widgets/brand.dart';
import '../widgets/language_switcher.dart';
import 'server_address_view_model.dart';

class ServerAddressView extends StatefulWidget {
  const ServerAddressView({super.key, required this.viewModel});

  final ServerAddressViewModel viewModel;

  @override
  State<ServerAddressView> createState() => _ServerAddressViewState();
}

class _ServerAddressViewState extends State<ServerAddressView> {
  late final TextEditingController _controller =
      TextEditingController(text: widget.viewModel.initialUrl);

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    await widget.viewModel.submit(_controller.text);
    if (mounted && widget.viewModel.status == ServerAddressStatus.saved) {
      context.go('/');
    }
  }

  String? _errorText(AppLocalizations l10n, ServerAddressStatus status) =>
      switch (status) {
        ServerAddressStatus.invalidUrl => l10n.errorInvalidUrl,
        ServerAddressStatus.unreachable => l10n.errorUnreachable,
        ServerAddressStatus.notAreaServer => l10n.errorNotAreaServer,
        _ => null,
      };

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(l10n.serverAddressTitle)),
      body: ListenableBuilder(
        listenable: widget.viewModel,
        builder: (context, _) {
          final status = widget.viewModel.status;
          final checking = status == ServerAddressStatus.checking;
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              const Brand(),
              const LanguageSwitcher(),
              const SizedBox(height: 16),
              Text(l10n.serverAddressIntro),
              const SizedBox(height: 16),
              TextField(
                controller: _controller,
                keyboardType: TextInputType.url,
                textInputAction: TextInputAction.done,
                autocorrect: false,
                enabled: !checking,
                onSubmitted: (_) => _submit(),
                decoration: InputDecoration(
                  labelText: l10n.serverAddressLabel,
                  hintText: l10n.serverAddressHint,
                  errorText: _errorText(l10n, status),
                  errorMaxLines: 3,
                ),
              ),
              const SizedBox(height: 16),
              FilledButton(
                onPressed: checking ? null : _submit,
                child: Text(l10n.connect),
              ),
              if (checking)
                Padding(
                  padding: const EdgeInsets.only(top: 16),
                  // liveRegion: TalkBack announces the status change.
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
                        Text(l10n.checking),
                      ],
                    ),
                  ),
                ),
            ],
          );
        },
      ),
    );
  }
}

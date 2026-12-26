import 'package:flutter/material.dart';

import '../../data/areas/area_repository.dart';
import '../../l10n/app_localizations.dart';
import 'load_view_model.dart';

/// What to tell the user when a call about automations fails.
String areaFailureText(AppLocalizations l10n, AreaFailure failure) =>
    switch (failure) {
      AreaFailure.unreachable => l10n.errorUnreachable,
      AreaFailure.server => l10n.errorServer,
      AreaFailure.unknown => l10n.errorUnknown,
    };

/// Loading, error and pull-to-refresh handling shared by the two list screens.
class LoadBody<T> extends StatelessWidget {
  const LoadBody({super.key, required this.viewModel, required this.children});

  final LoadViewModel<T> viewModel;

  /// Content once the first load succeeded.
  final List<Widget> Function(List<T> items) children;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final items = viewModel.items;
    final failure = viewModel.failure;
    final error = failure == null ? null : areaFailureText(l10n, failure);
    return RefreshIndicator(
      onRefresh: viewModel.load,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(16),
        children: [
          if (viewModel.loading)
            LinearProgressIndicator(semanticsLabel: l10n.pleaseWait),
          if (error != null) ...[
            Semantics(
              liveRegion: true,
              child: Text(
                error,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            ),
            const SizedBox(height: 8),
            OutlinedButton(
              onPressed: viewModel.load,
              child: Semantics(
                label: l10n.retryAction,
                excludeSemantics: true,
                child: Text(l10n.retry),
              ),
            ),
          ],
          if (items != null) ...children(items),
        ],
      ),
    );
  }
}

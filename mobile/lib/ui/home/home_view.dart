import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/areas/area_repository.dart';
import '../../data/storage/session_store.dart';
import '../../data/storage/settings_store.dart';
import '../../l10n/app_localizations.dart';
import '../areas/areas_view_model.dart';
import '../areas/load_body.dart';
import '../areas/runs_view.dart';

/// The user's automations: switch them on or off, open their executions.
class HomeView extends StatefulWidget {
  const HomeView({
    super.key,
    required this.settings,
    required this.session,
    required this.viewModel,
  });

  final SettingsStore settings;
  final SessionStore session;
  final AreasViewModel viewModel;

  @override
  State<HomeView> createState() => _HomeViewState();
}

class _HomeViewState extends State<HomeView> {
  /// Kept here: the router may rebuild this screen with a new view model.
  late final AreasViewModel vm = widget.viewModel;

  @override
  void initState() {
    super.initState();
    vm.load();
  }

  @override
  void dispose() {
    vm.dispose();
    super.dispose();
  }

  Future<void> _toggle(AreaSummary area, bool enabled) async {
    final messenger = ScaffoldMessenger.of(context);
    final l10n = AppLocalizations.of(context);
    final failure = await vm.setEnabled(area, enabled);
    if (failure != null) {
      messenger.showSnackBar(SnackBar(
        content: Text('${l10n.toggleFailed(area.name)} '
            '${areaFailureText(l10n, failure)}'),
      ));
    }
  }

  /// Opens the executions, then reloads: the last status may have changed.
  Future<void> _open(AreaSummary area) async {
    await context.push(Uri(
      path: '/areas/${area.id}',
      queryParameters: {'name': area.name},
    ).toString());
    if (mounted) await vm.load();
  }

  String _subtitle(AppLocalizations l10n, AreaSummary area) {
    final state = area.enabled ? l10n.areaOn : l10n.areaOff;
    final last = area.lastRunStatus;
    if (last == null) return state;
    return '$state\n${l10n.lastRun(runStatusLabel(l10n, last).$2)}';
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.homeTitle),
        actions: [
          IconButton(
            tooltip: l10n.refresh,
            icon: const Icon(Icons.refresh),
            onPressed: vm.load,
          ),
          IconButton(
            tooltip: l10n.logout,
            icon: const Icon(Icons.logout),
            // The router sends the user back to the login screen.
            onPressed: widget.session.clear,
          ),
        ],
      ),
      body: ListenableBuilder(
        listenable: vm,
        builder: (context, _) => LoadBody<AreaSummary>(
          viewModel: vm,
          children: (areas) => [
            if (areas.isEmpty) Text(l10n.areasEmpty),
            for (final area in areas)
              Card(
                child: Row(
                  children: [
                    Expanded(
                      child: ListTile(
                        title: Text(area.name),
                        subtitle: Text(_subtitle(l10n, area)),
                        onTap: () => _open(area),
                      ),
                    ),
                    Semantics(
                      container: true,
                      label: l10n.toggleArea(area.name),
                      child: Switch(
                        value: area.enabled,
                        onChanged: vm.saving.contains(area.id)
                            ? null
                            : (value) => _toggle(area, value),
                      ),
                    ),
                    const SizedBox(width: 8),
                  ],
                ),
              ),
            const SizedBox(height: 16),
            Text(l10n.homeConnectedTo(widget.settings.serverUrl ?? '')),
            const SizedBox(height: 8),
            OutlinedButton(
              onPressed: () => context.go('/server'),
              child: Text(l10n.changeServer),
            ),
          ],
        ),
      ),
    );
  }
}

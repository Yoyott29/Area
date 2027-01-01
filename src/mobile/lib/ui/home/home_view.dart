import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/areas/area_repository.dart';
import '../../data/storage/session_store.dart';
import '../../data/storage/settings_store.dart';
import '../../l10n/app_localizations.dart';
import '../areas/areas_view_model.dart';
import '../areas/load_body.dart';
import '../theme.dart';
import '../widgets/language_switcher.dart';
import '../widgets/status.dart';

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
            if (areas.isEmpty)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Column(
                    children: [
                      const Icon(Icons.bolt,
                          size: 40, color: AreaColors.accent),
                      const SizedBox(height: 12),
                      Text(l10n.areasEmpty, textAlign: TextAlign.center),
                    ],
                  ),
                ),
              ),
            for (final area in areas)
              _AreaCard(
                area: area,
                onOpen: () => _open(area),
                onToggle: vm.saving.contains(area.id)
                    ? null
                    : (value) => _toggle(area, value),
              ),
            const SizedBox(height: 16),
            Text(
              l10n.homeConnectedTo(widget.settings.serverUrl ?? ''),
              textAlign: TextAlign.center,
              style: const TextStyle(color: AreaColors.muted),
            ),
            const SizedBox(height: 8),
            const LanguageSwitcher(),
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

/// One automation: name, trigger, state, last run and its switch.
class _AreaCard extends StatelessWidget {
  const _AreaCard({
    required this.area,
    required this.onOpen,
    required this.onToggle,
  });

  final AreaSummary area;
  final VoidCallback onOpen;
  final ValueChanged<bool>? onToggle;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final last = area.lastRunStatus;
    // The tile is announced as one thing, in the order it is drawn.
    final spoken = [
      area.name,
      nodeName(l10n, area.triggerType),
      area.enabled ? l10n.areaOn : l10n.areaOff,
      if (last != null) l10n.lastRun(runStatus(l10n, last).$2),
    ].join(', ');
    return Card(
      child: Row(
        children: [
          Expanded(
            child: Semantics(
              container: true,
              button: true,
              label: spoken,
              excludeSemantics: true,
              // Excluding the children also drops the InkWell's tap action.
              onTap: onOpen,
              child: InkWell(
                onTap: onOpen,
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        area.name,
                        style: const TextStyle(
                          color: AreaColors.heading,
                          fontFamily: displayFont,
                          fontSize: 17,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        nodeName(l10n, area.triggerType),
                        style: const TextStyle(color: AreaColors.muted),
                      ),
                      const SizedBox(height: 10),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          StatusPill(
                            icon: area.enabled ? Icons.bolt : Icons.pause,
                            label: area.enabled ? l10n.areaOn : l10n.areaOff,
                            color: area.enabled
                                ? AreaColors.success
                                : AreaColors.muted,
                          ),
                          if (last != null) _lastRun(l10n, last),
                        ],
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
          Semantics(
            container: true,
            label: l10n.toggleArea(area.name),
            child: Switch(value: area.enabled, onChanged: onToggle),
          ),
          const SizedBox(width: 12),
        ],
      ),
    );
  }

  Widget _lastRun(AppLocalizations l10n, String status) {
    final (icon, label, color) = runStatus(l10n, status);
    return StatusPill(icon: icon, label: l10n.lastRun(label), color: color);
  }
}

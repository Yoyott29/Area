import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../l10n/app_localizations.dart';
import '../theme.dart';

/// The pages of the top menu, in the order they are listed.
enum AppPage {
  dashboard('/dashboard', Icons.dashboard_outlined),
  workflows('/workflows', Icons.bolt),
  services('/services', Icons.extension_outlined),
  logs('/logs', Icons.receipt_long_outlined),
  settings('/settings', Icons.settings_outlined);

  const AppPage(this.path, this.icon);

  final String path;
  final IconData icon;

  String label(AppLocalizations l10n) => switch (this) {
        AppPage.dashboard => l10n.pageDashboard,
        AppPage.workflows => l10n.pageWorkflows,
        AppPage.services => l10n.pageServices,
        AppPage.logs => l10n.pageLogs,
        AppPage.settings => l10n.pageSettings,
      };
}

/// The app bar of the five pages: its title is the menu.
class TopBar extends StatelessWidget implements PreferredSizeWidget {
  const TopBar({super.key, required this.current, this.actions});

  final AppPage current;
  final List<Widget>? actions;

  @override
  Size get preferredSize => const Size.fromHeight(kToolbarHeight);

  @override
  Widget build(BuildContext context) =>
      AppBar(title: TopMenu(current: current), actions: actions);
}

/// Shows the current page; opens the list of the five pages.
class TopMenu extends StatelessWidget {
  const TopMenu({super.key, required this.current});

  final AppPage current;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return PopupMenuButton<AppPage>(
      tooltip: l10n.openMenu,
      position: PopupMenuPosition.under,
      color: AreaColors.raised,
      onSelected: (page) {
        if (page != current) context.go(page.path);
      },
      itemBuilder: (context) => [
        for (final page in AppPage.values)
          PopupMenuItem<AppPage>(
            value: page,
            child: Semantics(
              selected: page == current,
              child: Row(
                children: [
                  Icon(page.icon, color: AreaColors.muted),
                  const SizedBox(width: 12),
                  Expanded(child: Text(page.label(l10n))),
                  if (page == current) ...[
                    const SizedBox(width: 12),
                    const Icon(Icons.check, color: AreaColors.accent),
                  ],
                ],
              ),
            ),
          ),
      ],
      child: Semantics(
        button: true,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 48),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Flexible(
                child: Text(
                  current.label(l10n),
                  overflow: TextOverflow.ellipsis,
                ),
              ),
              const Icon(Icons.arrow_drop_down, color: AreaColors.muted),
            ],
          ),
        ),
      ),
    );
  }
}

/// A page whose content is not built yet.
class PlaceholderView extends StatelessWidget {
  const PlaceholderView({super.key, required this.page});

  final AppPage page;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: TopBar(current: page),
      body: Center(child: Text(AppLocalizations.of(context).pageEmpty)),
    );
  }
}

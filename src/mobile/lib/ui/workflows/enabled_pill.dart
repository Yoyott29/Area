import 'package:flutter/material.dart';

import '../../l10n/app_localizations.dart';
import '../theme.dart';
import '../widgets/status.dart';

/// Says whether an automation is on or off.
class EnabledPill extends StatelessWidget {
  const EnabledPill({super.key, required this.enabled});

  final bool enabled;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return StatusPill(
      icon: enabled ? Icons.bolt : Icons.pause,
      label: enabled ? l10n.areaOn : l10n.areaOff,
      color: enabled ? AreaColors.success : AreaColors.muted,
    );
  }
}

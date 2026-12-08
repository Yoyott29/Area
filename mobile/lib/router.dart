import 'package:go_router/go_router.dart';

import 'data/api/server_probe.dart';
import 'data/storage/settings_store.dart';
import 'ui/home/home_view.dart';
import 'ui/settings/server_address_view.dart';
import 'ui/settings/server_address_view_model.dart';

GoRouter buildRouter(SettingsStore settings, ServerProbe probe) {
  return GoRouter(
    refreshListenable: settings,
    initialLocation: '/',
    redirect: (context, state) {
      // No server address saved yet: configuring it comes first.
      final hasServer = settings.serverUrl != null;
      if (!hasServer && state.matchedLocation != '/server') return '/server';
      return null;
    },
    routes: [
      GoRoute(
        path: '/',
        builder: (context, state) => HomeView(settings: settings),
      ),
      GoRoute(
        path: '/server',
        builder: (context, state) => ServerAddressView(
          viewModel: ServerAddressViewModel(settings: settings, probe: probe),
        ),
      ),
    ],
  );
}

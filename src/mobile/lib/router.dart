import 'package:flutter/foundation.dart';
import 'package:go_router/go_router.dart';

import 'data/api/api_client.dart';
import 'data/api/server_probe.dart';
import 'data/areas/area_repository.dart';
import 'data/auth/auth_repository.dart';
import 'data/storage/session_store.dart';
import 'data/storage/settings_store.dart';
import 'ui/areas/runs_view.dart';
import 'ui/areas/runs_view_model.dart';
import 'ui/auth/auth_form_view_model.dart';
import 'ui/auth/login_view.dart';
import 'ui/auth/register_view.dart';
import 'ui/settings/account_source.dart';
import 'ui/settings/server_address_view.dart';
import 'ui/settings/server_address_view_model.dart';
import 'ui/settings/settings_view.dart';
import 'ui/settings/settings_view_model.dart';
import 'ui/widgets/top_menu.dart';
import 'ui/workflows/workflow_view.dart';
import 'ui/workflows/workflow_view_model.dart';
import 'ui/workflows/workflows_view.dart';
import 'ui/workflows/workflows_view_model.dart';

/// Screens that can be opened without being logged in.
const _openRoutes = {'/server', '/login', '/register'};

GoRouter buildRouter({
  required SettingsStore settings,
  required SessionStore session,
  required ServerProbe probe,
  required AuthRepository auth,
  required AreaRepository areas,
}) {
  final account = HttpAccountSource(createApiClient(settings, session));
  return GoRouter(
    refreshListenable: Listenable.merge([settings, session]),
    initialLocation: '/',
    redirect: (context, state) {
      final location = state.matchedLocation;
      // 1. No server address saved yet: configuring it comes first.
      if (settings.serverUrl == null) {
        return location == '/server' ? null : '/server';
      }
      // 2. Not logged in (or the token expired): only the open screens are reachable.
      if (!session.isLoggedIn) {
        return _openRoutes.contains(location) ? null : '/login';
      }
      // 3. Logged in: no reason to stay on the login or register screens.
      if (location == '/login' || location == '/register') return '/';
      return null;
    },
    routes: [
      // The app opens on the workflows.
      GoRoute(path: '/', redirect: (context, state) => '/workflows'),
      GoRoute(
        path: '/dashboard',
        builder: (context, state) =>
            const PlaceholderView(page: AppPage.dashboard),
      ),
      GoRoute(
        path: '/workflows',
        builder: (context, state) =>
            WorkflowsView(viewModel: WorkflowsViewModel(areas)),
      ),
      GoRoute(
        path: '/workflows/:id',
        builder: (context, state) => WorkflowView(
          title: state.uri.queryParameters['name'] ?? '',
          viewModel: WorkflowViewModel(areas, state.pathParameters['id']!),
        ),
      ),
      GoRoute(
        path: '/services',
        builder: (context, state) =>
            const PlaceholderView(page: AppPage.services),
      ),
      GoRoute(
        path: '/logs',
        builder: (context, state) => const PlaceholderView(page: AppPage.logs),
      ),
      GoRoute(
        path: '/settings',
        builder: (context, state) => SettingsView(
          settings: settings,
          session: session,
          viewModel: SettingsViewModel(
            AccountScope.maybeOf(context) ?? account,
          ),
        ),
      ),
      GoRoute(
        path: '/areas/:id',
        builder: (context, state) => RunsView(
          title: state.uri.queryParameters['name'] ?? '',
          viewModel: RunsViewModel(areas, state.pathParameters['id']!),
        ),
      ),
      GoRoute(
        path: '/server',
        builder: (context, state) => ServerAddressView(
          viewModel: ServerAddressViewModel(
            settings: settings,
            probe: probe,
            session: session,
          ),
        ),
      ),
      GoRoute(
        path: '/login',
        builder: (context, state) => LoginView(
          viewModel: LoginViewModel(auth: auth, session: session),
        ),
      ),
      GoRoute(
        path: '/register',
        builder: (context, state) => RegisterView(
          viewModel: RegisterViewModel(auth: auth, session: session),
        ),
      ),
    ],
  );
}

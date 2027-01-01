// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get appTitle => 'AREA';

  @override
  String get serverAddressTitle => 'Server address';

  @override
  String get serverAddressIntro => 'Enter the address of your AREA server.';

  @override
  String get serverAddressLabel => 'Server address';

  @override
  String get serverAddressHint => 'http://192.168.1.10:8080';

  @override
  String get connect => 'Connect';

  @override
  String get checking => 'Checking the server...';

  @override
  String get errorInvalidUrl =>
      'Enter a valid address starting with http:// or https://';

  @override
  String get errorUnreachable =>
      'The server cannot be reached. Check the address and your network.';

  @override
  String get errorNotAreaServer =>
      'This address does not look like an AREA server.';

  @override
  String homeConnectedTo(String url) {
    return 'Connected to $url';
  }

  @override
  String get changeServer => 'Change server';

  @override
  String get loginTitle => 'Log in';

  @override
  String get loginButton => 'Log in';

  @override
  String get registerTitle => 'Create an account';

  @override
  String get registerButton => 'Create account';

  @override
  String get goToRegister => 'Create an account';

  @override
  String get goToLogin => 'I already have an account';

  @override
  String get emailLabel => 'Email';

  @override
  String get passwordLabel => 'Password';

  @override
  String get showPassword => 'Show password';

  @override
  String get hidePassword => 'Hide password';

  @override
  String get pleaseWait => 'Please wait...';

  @override
  String get logout => 'Log out';

  @override
  String get errorInvalidEmail => 'Enter a valid email address.';

  @override
  String get errorPasswordRequired => 'Enter your password.';

  @override
  String get errorInvalidCredentials => 'Wrong email or password.';

  @override
  String get errorEmailTaken => 'An account already exists with this email.';

  @override
  String get errorServer => 'The server had a problem. Try again in a moment.';

  @override
  String get errorUnknown => 'Something went wrong. Try again.';

  @override
  String get retry => 'Retry';

  @override
  String get refresh => 'Refresh';

  @override
  String get areasEmpty => 'No automation yet. Create one on the web client.';

  @override
  String get areaOn => 'On';

  @override
  String get areaOff => 'Off';

  @override
  String toggleArea(String name) {
    return 'Enable $name';
  }

  @override
  String toggleFailed(String name) {
    return '\"$name\" could not be changed.';
  }

  @override
  String get runsEmpty => 'No execution yet.';

  @override
  String get statusSucceeded => 'Succeeded';

  @override
  String get statusFailed => 'Failed';

  @override
  String get statusQueued => 'Queued';

  @override
  String get statusRunning => 'Running';

  @override
  String get statusRetry => 'Waiting to retry';

  @override
  String get stepNewIssue => 'GitHub: new issue';

  @override
  String get stepCondition => 'Condition';

  @override
  String get stepDiscord => 'Discord message';

  @override
  String get stepNtfy => 'ntfy notification';

  @override
  String get stepNewMessage => 'Gmail: new message';

  @override
  String get stepSendEmail => 'Gmail email';

  @override
  String get stepCommentIssue => 'GitHub comment';

  @override
  String get checkNow => 'Check now';

  @override
  String get checkingNow => 'Checking for new events...';

  @override
  String get checkDone => 'Done: the automation ran.';

  @override
  String get checkNothingNew => 'No new event found.';

  @override
  String get checkFailed =>
      'The automation ran and failed. Open the execution below.';

  @override
  String get checkStillRunning => 'Still running. Refresh in a moment.';

  @override
  String get noNewEvent => 'No new event';

  @override
  String get checkNowAction =>
      'Run this automation now and check for new events';

  @override
  String get retryAction => 'Retry loading the list';

  @override
  String runEntryLabel(String status, String when, int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count steps',
      one: '1 step',
      zero: 'no step',
    );
    return 'Execution $status, $when, $_temp0';
  }

  @override
  String lastRun(String status) {
    return 'Last run: $status';
  }

  @override
  String get errorPasswordLength => 'The password needs 8 to 128 characters.';

  @override
  String get errorValueRefused => 'The server refused this value.';

  @override
  String get stepTimer => 'Timer';

  @override
  String get languageLabel => 'Language';

  @override
  String get pageDashboard => 'Dashboard';

  @override
  String get pageWorkflows => 'Workflows';

  @override
  String get pageServices => 'Services';

  @override
  String get pageLogs => 'Logs';

  @override
  String get pageSettings => 'Settings';

  @override
  String get openMenu => 'Open the menu';

  @override
  String get pageEmpty => 'Nothing here yet.';

  @override
  String get accountEmailUnavailable => 'The email could not be loaded.';

  @override
  String get stepNewPullRequest => 'GitHub: new pull request';

  @override
  String get stepDailyTimer => 'Daily timer';

  @override
  String get stepDiscordEmbed => 'Discord rich card';

  @override
  String get stepNtfyPriority => 'ntfy priority notification';

  @override
  String get stepNewNotionPage => 'Notion: new page';

  @override
  String get stepCreateNotionPage => 'Notion page';

  @override
  String get workflowsSearch => 'Search by name';

  @override
  String get workflowsNoMatch => 'No automation matches.';

  @override
  String get filterAll => 'All';

  @override
  String get filterActive => 'Active';

  @override
  String get filterPaused => 'Paused';

  @override
  String get filterFailing => 'Failing';

  @override
  String get workflowTrigger => 'Trigger';

  @override
  String get workflowAlways => 'Always';

  @override
  String get workflowThen => 'Then';

  @override
  String get workflowElse => 'Else';

  @override
  String get workflowNoAction => 'No action.';

  @override
  String get workflowRuns => 'Executions';

  @override
  String get runNow => 'Run now';

  @override
  String get operatorEquals => 'equals';

  @override
  String get operatorNotEquals => 'does not equal';

  @override
  String get operatorContains => 'contains';

  @override
  String get operatorNotContains => 'does not contain';

  @override
  String get operatorStartsWith => 'starts with';

  @override
  String get operatorEndsWith => 'ends with';

  @override
  String get operatorGreaterThan => 'is greater than';

  @override
  String get operatorLessThan => 'is less than';

  @override
  String get operatorIsEmpty => 'is empty';

  @override
  String get operatorIsNotEmpty => 'is not empty';
}

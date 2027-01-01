import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/intl.dart' as intl;

import 'app_localizations_en.dart';
import 'app_localizations_fr.dart';

// ignore_for_file: type=lint

/// Callers can lookup localized strings with an instance of AppLocalizations
/// returned by `AppLocalizations.of(context)`.
///
/// Applications need to include `AppLocalizations.delegate()` in their app's
/// `localizationDelegates` list, and the locales they support in the app's
/// `supportedLocales` list. For example:
///
/// ```dart
/// import 'l10n/app_localizations.dart';
///
/// return MaterialApp(
///   localizationsDelegates: AppLocalizations.localizationsDelegates,
///   supportedLocales: AppLocalizations.supportedLocales,
///   home: MyApplicationHome(),
/// );
/// ```
///
/// ## Update pubspec.yaml
///
/// Please make sure to update your pubspec.yaml to include the following
/// packages:
///
/// ```yaml
/// dependencies:
///   # Internationalization support.
///   flutter_localizations:
///     sdk: flutter
///   intl: any # Use the pinned version from flutter_localizations
///
///   # Rest of dependencies
/// ```
///
/// ## iOS Applications
///
/// iOS applications define key application metadata, including supported
/// locales, in an Info.plist file that is built into the application bundle.
/// To configure the locales supported by your app, you’ll need to edit this
/// file.
///
/// First, open your project’s ios/Runner.xcworkspace Xcode workspace file.
/// Then, in the Project Navigator, open the Info.plist file under the Runner
/// project’s Runner folder.
///
/// Next, select the Information Property List item, select Add Item from the
/// Editor menu, then select Localizations from the pop-up menu.
///
/// Select and expand the newly-created Localizations item then, for each
/// locale your application supports, add a new item and select the locale
/// you wish to add from the pop-up menu in the Value field. This list should
/// be consistent with the languages listed in the AppLocalizations.supportedLocales
/// property.
abstract class AppLocalizations {
  AppLocalizations(String locale)
      : localeName = intl.Intl.canonicalizedLocale(locale.toString());

  final String localeName;

  static AppLocalizations of(BuildContext context) {
    return Localizations.of<AppLocalizations>(context, AppLocalizations)!;
  }

  static const LocalizationsDelegate<AppLocalizations> delegate =
      _AppLocalizationsDelegate();

  /// A list of this localizations delegate along with the default localizations
  /// delegates.
  ///
  /// Returns a list of localizations delegates containing this delegate along with
  /// GlobalMaterialLocalizations.delegate, GlobalCupertinoLocalizations.delegate,
  /// and GlobalWidgetsLocalizations.delegate.
  ///
  /// Additional delegates can be added by appending to this list in
  /// MaterialApp. This list does not have to be used at all if a custom list
  /// of delegates is preferred or required.
  static const List<LocalizationsDelegate<dynamic>> localizationsDelegates =
      <LocalizationsDelegate<dynamic>>[
    delegate,
    GlobalMaterialLocalizations.delegate,
    GlobalCupertinoLocalizations.delegate,
    GlobalWidgetsLocalizations.delegate,
  ];

  /// A list of this localizations delegate's supported locales.
  static const List<Locale> supportedLocales = <Locale>[
    Locale('en'),
    Locale('fr')
  ];

  /// No description provided for @appTitle.
  ///
  /// In en, this message translates to:
  /// **'AREA'**
  String get appTitle;

  /// No description provided for @serverAddressTitle.
  ///
  /// In en, this message translates to:
  /// **'Server address'**
  String get serverAddressTitle;

  /// No description provided for @serverAddressIntro.
  ///
  /// In en, this message translates to:
  /// **'Enter the address of your AREA server.'**
  String get serverAddressIntro;

  /// No description provided for @serverAddressLabel.
  ///
  /// In en, this message translates to:
  /// **'Server address'**
  String get serverAddressLabel;

  /// No description provided for @serverAddressHint.
  ///
  /// In en, this message translates to:
  /// **'http://192.168.1.10:8080'**
  String get serverAddressHint;

  /// No description provided for @connect.
  ///
  /// In en, this message translates to:
  /// **'Connect'**
  String get connect;

  /// No description provided for @checking.
  ///
  /// In en, this message translates to:
  /// **'Checking the server...'**
  String get checking;

  /// No description provided for @errorInvalidUrl.
  ///
  /// In en, this message translates to:
  /// **'Enter a valid address starting with http:// or https://'**
  String get errorInvalidUrl;

  /// No description provided for @errorUnreachable.
  ///
  /// In en, this message translates to:
  /// **'The server cannot be reached. Check the address and your network.'**
  String get errorUnreachable;

  /// No description provided for @errorNotAreaServer.
  ///
  /// In en, this message translates to:
  /// **'This address does not look like an AREA server.'**
  String get errorNotAreaServer;

  /// No description provided for @homeConnectedTo.
  ///
  /// In en, this message translates to:
  /// **'Connected to {url}'**
  String homeConnectedTo(String url);

  /// No description provided for @changeServer.
  ///
  /// In en, this message translates to:
  /// **'Change server'**
  String get changeServer;

  /// No description provided for @loginTitle.
  ///
  /// In en, this message translates to:
  /// **'Log in'**
  String get loginTitle;

  /// No description provided for @loginButton.
  ///
  /// In en, this message translates to:
  /// **'Log in'**
  String get loginButton;

  /// No description provided for @registerTitle.
  ///
  /// In en, this message translates to:
  /// **'Create an account'**
  String get registerTitle;

  /// No description provided for @registerButton.
  ///
  /// In en, this message translates to:
  /// **'Create account'**
  String get registerButton;

  /// No description provided for @goToRegister.
  ///
  /// In en, this message translates to:
  /// **'Create an account'**
  String get goToRegister;

  /// No description provided for @goToLogin.
  ///
  /// In en, this message translates to:
  /// **'I already have an account'**
  String get goToLogin;

  /// No description provided for @emailLabel.
  ///
  /// In en, this message translates to:
  /// **'Email'**
  String get emailLabel;

  /// No description provided for @passwordLabel.
  ///
  /// In en, this message translates to:
  /// **'Password'**
  String get passwordLabel;

  /// No description provided for @showPassword.
  ///
  /// In en, this message translates to:
  /// **'Show password'**
  String get showPassword;

  /// No description provided for @hidePassword.
  ///
  /// In en, this message translates to:
  /// **'Hide password'**
  String get hidePassword;

  /// No description provided for @pleaseWait.
  ///
  /// In en, this message translates to:
  /// **'Please wait...'**
  String get pleaseWait;

  /// No description provided for @logout.
  ///
  /// In en, this message translates to:
  /// **'Log out'**
  String get logout;

  /// No description provided for @errorInvalidEmail.
  ///
  /// In en, this message translates to:
  /// **'Enter a valid email address.'**
  String get errorInvalidEmail;

  /// No description provided for @errorPasswordRequired.
  ///
  /// In en, this message translates to:
  /// **'Enter your password.'**
  String get errorPasswordRequired;

  /// No description provided for @errorInvalidCredentials.
  ///
  /// In en, this message translates to:
  /// **'Wrong email or password.'**
  String get errorInvalidCredentials;

  /// No description provided for @errorEmailTaken.
  ///
  /// In en, this message translates to:
  /// **'An account already exists with this email.'**
  String get errorEmailTaken;

  /// No description provided for @errorServer.
  ///
  /// In en, this message translates to:
  /// **'The server had a problem. Try again in a moment.'**
  String get errorServer;

  /// No description provided for @errorUnknown.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong. Try again.'**
  String get errorUnknown;

  /// No description provided for @retry.
  ///
  /// In en, this message translates to:
  /// **'Retry'**
  String get retry;

  /// No description provided for @refresh.
  ///
  /// In en, this message translates to:
  /// **'Refresh'**
  String get refresh;

  /// No description provided for @areasEmpty.
  ///
  /// In en, this message translates to:
  /// **'No automation yet. Create one on the web client.'**
  String get areasEmpty;

  /// No description provided for @areaOn.
  ///
  /// In en, this message translates to:
  /// **'On'**
  String get areaOn;

  /// No description provided for @areaOff.
  ///
  /// In en, this message translates to:
  /// **'Off'**
  String get areaOff;

  /// No description provided for @toggleArea.
  ///
  /// In en, this message translates to:
  /// **'Enable {name}'**
  String toggleArea(String name);

  /// No description provided for @toggleFailed.
  ///
  /// In en, this message translates to:
  /// **'\"{name}\" could not be changed.'**
  String toggleFailed(String name);

  /// No description provided for @runsEmpty.
  ///
  /// In en, this message translates to:
  /// **'No execution yet.'**
  String get runsEmpty;

  /// No description provided for @statusSucceeded.
  ///
  /// In en, this message translates to:
  /// **'Succeeded'**
  String get statusSucceeded;

  /// No description provided for @statusFailed.
  ///
  /// In en, this message translates to:
  /// **'Failed'**
  String get statusFailed;

  /// No description provided for @statusQueued.
  ///
  /// In en, this message translates to:
  /// **'Queued'**
  String get statusQueued;

  /// No description provided for @statusRunning.
  ///
  /// In en, this message translates to:
  /// **'Running'**
  String get statusRunning;

  /// No description provided for @statusRetry.
  ///
  /// In en, this message translates to:
  /// **'Waiting to retry'**
  String get statusRetry;

  /// No description provided for @stepNewIssue.
  ///
  /// In en, this message translates to:
  /// **'GitHub: new issue'**
  String get stepNewIssue;

  /// No description provided for @stepCondition.
  ///
  /// In en, this message translates to:
  /// **'Condition'**
  String get stepCondition;

  /// No description provided for @stepDiscord.
  ///
  /// In en, this message translates to:
  /// **'Discord message'**
  String get stepDiscord;

  /// No description provided for @stepNtfy.
  ///
  /// In en, this message translates to:
  /// **'ntfy notification'**
  String get stepNtfy;

  /// No description provided for @stepNewMessage.
  ///
  /// In en, this message translates to:
  /// **'Gmail: new message'**
  String get stepNewMessage;

  /// No description provided for @stepSendEmail.
  ///
  /// In en, this message translates to:
  /// **'Gmail email'**
  String get stepSendEmail;

  /// No description provided for @stepCommentIssue.
  ///
  /// In en, this message translates to:
  /// **'GitHub comment'**
  String get stepCommentIssue;

  /// No description provided for @checkNow.
  ///
  /// In en, this message translates to:
  /// **'Check now'**
  String get checkNow;

  /// No description provided for @checkingNow.
  ///
  /// In en, this message translates to:
  /// **'Checking for new events...'**
  String get checkingNow;

  /// No description provided for @checkDone.
  ///
  /// In en, this message translates to:
  /// **'Done: the automation ran.'**
  String get checkDone;

  /// No description provided for @checkNothingNew.
  ///
  /// In en, this message translates to:
  /// **'No new event found.'**
  String get checkNothingNew;

  /// No description provided for @checkFailed.
  ///
  /// In en, this message translates to:
  /// **'The automation ran and failed. Open the execution below.'**
  String get checkFailed;

  /// No description provided for @checkStillRunning.
  ///
  /// In en, this message translates to:
  /// **'Still running. Refresh in a moment.'**
  String get checkStillRunning;

  /// No description provided for @noNewEvent.
  ///
  /// In en, this message translates to:
  /// **'No new event'**
  String get noNewEvent;

  /// No description provided for @checkNowAction.
  ///
  /// In en, this message translates to:
  /// **'Run this automation now and check for new events'**
  String get checkNowAction;

  /// No description provided for @retryAction.
  ///
  /// In en, this message translates to:
  /// **'Retry loading the list'**
  String get retryAction;

  /// No description provided for @runEntryLabel.
  ///
  /// In en, this message translates to:
  /// **'Execution {status}, {when}, {count, plural, =0{no step} =1{1 step} other{{count} steps}}'**
  String runEntryLabel(String status, String when, int count);

  /// No description provided for @lastRun.
  ///
  /// In en, this message translates to:
  /// **'Last run: {status}'**
  String lastRun(String status);

  /// No description provided for @errorPasswordLength.
  ///
  /// In en, this message translates to:
  /// **'The password needs 8 to 128 characters.'**
  String get errorPasswordLength;

  /// No description provided for @errorValueRefused.
  ///
  /// In en, this message translates to:
  /// **'The server refused this value.'**
  String get errorValueRefused;

  /// No description provided for @stepTimer.
  ///
  /// In en, this message translates to:
  /// **'Timer'**
  String get stepTimer;

  /// No description provided for @languageLabel.
  ///
  /// In en, this message translates to:
  /// **'Language'**
  String get languageLabel;

  /// No description provided for @pageDashboard.
  ///
  /// In en, this message translates to:
  /// **'Dashboard'**
  String get pageDashboard;

  /// No description provided for @pageWorkflows.
  ///
  /// In en, this message translates to:
  /// **'Workflows'**
  String get pageWorkflows;

  /// No description provided for @pageServices.
  ///
  /// In en, this message translates to:
  /// **'Services'**
  String get pageServices;

  /// No description provided for @pageLogs.
  ///
  /// In en, this message translates to:
  /// **'Logs'**
  String get pageLogs;

  /// No description provided for @pageSettings.
  ///
  /// In en, this message translates to:
  /// **'Settings'**
  String get pageSettings;

  /// No description provided for @openMenu.
  ///
  /// In en, this message translates to:
  /// **'Open the menu'**
  String get openMenu;

  /// No description provided for @pageEmpty.
  ///
  /// In en, this message translates to:
  /// **'Nothing here yet.'**
  String get pageEmpty;

  /// No description provided for @accountEmailUnavailable.
  ///
  /// In en, this message translates to:
  /// **'The email could not be loaded.'**
  String get accountEmailUnavailable;

  /// No description provided for @stepNewPullRequest.
  ///
  /// In en, this message translates to:
  /// **'GitHub: new pull request'**
  String get stepNewPullRequest;

  /// No description provided for @stepDailyTimer.
  ///
  /// In en, this message translates to:
  /// **'Daily timer'**
  String get stepDailyTimer;

  /// No description provided for @stepDiscordEmbed.
  ///
  /// In en, this message translates to:
  /// **'Discord rich card'**
  String get stepDiscordEmbed;

  /// No description provided for @stepNtfyPriority.
  ///
  /// In en, this message translates to:
  /// **'ntfy priority notification'**
  String get stepNtfyPriority;

  /// No description provided for @stepNewNotionPage.
  ///
  /// In en, this message translates to:
  /// **'Notion: new page'**
  String get stepNewNotionPage;

  /// No description provided for @stepCreateNotionPage.
  ///
  /// In en, this message translates to:
  /// **'Notion page'**
  String get stepCreateNotionPage;

  /// No description provided for @workflowsSearch.
  ///
  /// In en, this message translates to:
  /// **'Search by name'**
  String get workflowsSearch;

  /// No description provided for @workflowsNoMatch.
  ///
  /// In en, this message translates to:
  /// **'No automation matches.'**
  String get workflowsNoMatch;

  /// No description provided for @filterAll.
  ///
  /// In en, this message translates to:
  /// **'All'**
  String get filterAll;

  /// No description provided for @filterActive.
  ///
  /// In en, this message translates to:
  /// **'Active'**
  String get filterActive;

  /// No description provided for @filterPaused.
  ///
  /// In en, this message translates to:
  /// **'Paused'**
  String get filterPaused;

  /// No description provided for @filterFailing.
  ///
  /// In en, this message translates to:
  /// **'Failing'**
  String get filterFailing;

  /// No description provided for @workflowTrigger.
  ///
  /// In en, this message translates to:
  /// **'Trigger'**
  String get workflowTrigger;

  /// No description provided for @workflowAlways.
  ///
  /// In en, this message translates to:
  /// **'Always'**
  String get workflowAlways;

  /// No description provided for @workflowThen.
  ///
  /// In en, this message translates to:
  /// **'Then'**
  String get workflowThen;

  /// No description provided for @workflowElse.
  ///
  /// In en, this message translates to:
  /// **'Else'**
  String get workflowElse;

  /// No description provided for @workflowNoAction.
  ///
  /// In en, this message translates to:
  /// **'No action.'**
  String get workflowNoAction;

  /// No description provided for @workflowRuns.
  ///
  /// In en, this message translates to:
  /// **'Executions'**
  String get workflowRuns;

  /// No description provided for @runNow.
  ///
  /// In en, this message translates to:
  /// **'Run now'**
  String get runNow;

  /// No description provided for @operatorEquals.
  ///
  /// In en, this message translates to:
  /// **'equals'**
  String get operatorEquals;

  /// No description provided for @operatorNotEquals.
  ///
  /// In en, this message translates to:
  /// **'does not equal'**
  String get operatorNotEquals;

  /// No description provided for @operatorContains.
  ///
  /// In en, this message translates to:
  /// **'contains'**
  String get operatorContains;

  /// No description provided for @operatorNotContains.
  ///
  /// In en, this message translates to:
  /// **'does not contain'**
  String get operatorNotContains;

  /// No description provided for @operatorStartsWith.
  ///
  /// In en, this message translates to:
  /// **'starts with'**
  String get operatorStartsWith;

  /// No description provided for @operatorEndsWith.
  ///
  /// In en, this message translates to:
  /// **'ends with'**
  String get operatorEndsWith;

  /// No description provided for @operatorGreaterThan.
  ///
  /// In en, this message translates to:
  /// **'is greater than'**
  String get operatorGreaterThan;

  /// No description provided for @operatorLessThan.
  ///
  /// In en, this message translates to:
  /// **'is less than'**
  String get operatorLessThan;

  /// No description provided for @operatorIsEmpty.
  ///
  /// In en, this message translates to:
  /// **'is empty'**
  String get operatorIsEmpty;

  /// No description provided for @operatorIsNotEmpty.
  ///
  /// In en, this message translates to:
  /// **'is not empty'**
  String get operatorIsNotEmpty;
}

class _AppLocalizationsDelegate
    extends LocalizationsDelegate<AppLocalizations> {
  const _AppLocalizationsDelegate();

  @override
  Future<AppLocalizations> load(Locale locale) {
    return SynchronousFuture<AppLocalizations>(lookupAppLocalizations(locale));
  }

  @override
  bool isSupported(Locale locale) =>
      <String>['en', 'fr'].contains(locale.languageCode);

  @override
  bool shouldReload(_AppLocalizationsDelegate old) => false;
}

AppLocalizations lookupAppLocalizations(Locale locale) {
  // Lookup logic when only language code is specified.
  switch (locale.languageCode) {
    case 'en':
      return AppLocalizationsEn();
    case 'fr':
      return AppLocalizationsFr();
  }

  throw FlutterError(
      'AppLocalizations.delegate failed to load unsupported locale "$locale". This is likely '
      'an issue with the localizations generation tool. Please file an issue '
      'on GitHub with a reproducible sample app and the gen-l10n configuration '
      'that was used.');
}

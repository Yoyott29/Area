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
  String get homeTitle => 'Automations';

  @override
  String homeConnectedTo(String url) {
    return 'Connected to $url';
  }

  @override
  String get homeComingSoon => 'Login and automations are coming next.';

  @override
  String get changeServer => 'Change server';
}

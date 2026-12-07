// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for French (`fr`).
class AppLocalizationsFr extends AppLocalizations {
  AppLocalizationsFr([String locale = 'fr']) : super(locale);

  @override
  String get appTitle => 'AREA';

  @override
  String get serverAddressTitle => 'Adresse du serveur';

  @override
  String get serverAddressIntro =>
      'Saisissez l\'adresse de votre serveur AREA.';

  @override
  String get serverAddressLabel => 'Adresse du serveur';

  @override
  String get serverAddressHint => 'http://192.168.1.10:8080';

  @override
  String get connect => 'Se connecter';

  @override
  String get checking => 'Vérification du serveur...';

  @override
  String get errorInvalidUrl =>
      'Saisissez une adresse valide commençant par http:// ou https://';

  @override
  String get errorUnreachable =>
      'Le serveur est injoignable. Vérifiez l\'adresse et votre réseau.';

  @override
  String get errorNotAreaServer =>
      'Cette adresse ne ressemble pas à un serveur AREA.';

  @override
  String get homeTitle => 'Automatisations';

  @override
  String homeConnectedTo(String url) {
    return 'Connecté à $url';
  }

  @override
  String get homeComingSoon =>
      'La connexion et les automatisations arrivent bientôt.';

  @override
  String get changeServer => 'Changer de serveur';
}

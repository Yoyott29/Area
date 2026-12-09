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
      'Vous êtes connecté. La liste des automatisations arrive bientôt.';

  @override
  String get changeServer => 'Changer de serveur';

  @override
  String get loginTitle => 'Connexion';

  @override
  String get loginButton => 'Se connecter';

  @override
  String get registerTitle => 'Créer un compte';

  @override
  String get registerButton => 'Créer le compte';

  @override
  String get goToRegister => 'Créer un compte';

  @override
  String get goToLogin => 'J\'ai déjà un compte';

  @override
  String get emailLabel => 'E-mail';

  @override
  String get passwordLabel => 'Mot de passe';

  @override
  String get showPassword => 'Afficher le mot de passe';

  @override
  String get hidePassword => 'Masquer le mot de passe';

  @override
  String get pleaseWait => 'Veuillez patienter...';

  @override
  String get logout => 'Se déconnecter';

  @override
  String get errorInvalidEmail => 'Saisissez une adresse e-mail valide.';

  @override
  String get errorPasswordRequired => 'Saisissez votre mot de passe.';

  @override
  String get errorInvalidCredentials => 'E-mail ou mot de passe incorrect.';

  @override
  String get errorEmailTaken => 'Un compte existe déjà avec cet e-mail.';

  @override
  String get errorServer =>
      'Le serveur a rencontré un problème. Réessayez dans un instant.';

  @override
  String get errorUnknown => 'Une erreur est survenue. Réessayez.';
}

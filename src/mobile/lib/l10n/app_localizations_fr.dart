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
  String homeConnectedTo(String url) {
    return 'Connecté à $url';
  }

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

  @override
  String get retry => 'Réessayer';

  @override
  String get refresh => 'Actualiser';

  @override
  String get areasEmpty =>
      'Aucune automatisation. Créez-en une sur le client web.';

  @override
  String get areaOn => 'Activée';

  @override
  String get areaOff => 'Désactivée';

  @override
  String toggleArea(String name) {
    return 'Activer $name';
  }

  @override
  String toggleFailed(String name) {
    return 'Impossible de modifier « $name ».';
  }

  @override
  String get runsEmpty => 'Aucune exécution pour le moment.';

  @override
  String get statusSucceeded => 'Réussie';

  @override
  String get statusFailed => 'Échec';

  @override
  String get statusQueued => 'En attente';

  @override
  String get statusRunning => 'En cours';

  @override
  String get statusRetry => 'Nouvel essai prévu';

  @override
  String get stepNewIssue => 'GitHub : nouvelle issue';

  @override
  String get stepCondition => 'Condition';

  @override
  String get stepDiscord => 'Message Discord';

  @override
  String get stepNtfy => 'Notification ntfy';

  @override
  String get stepNewMessage => 'Gmail : nouveau message';

  @override
  String get stepSendEmail => 'E-mail Gmail';

  @override
  String get stepCommentIssue => 'Commentaire GitHub';

  @override
  String get checkNow => 'Vérifier maintenant';

  @override
  String get checkingNow => 'Recherche de nouveaux événements...';

  @override
  String get checkDone => 'Terminé : l’automatisation a été exécutée.';

  @override
  String get checkNothingNew => 'Aucun nouvel événement.';

  @override
  String get checkFailed =>
      'L’automatisation a échoué. Ouvrez l’exécution ci-dessous.';

  @override
  String get checkStillRunning =>
      'Toujours en cours. Actualisez dans un instant.';

  @override
  String get noNewEvent => 'Aucun nouvel événement';

  @override
  String get checkNowAction =>
      'Lancer cette automatisation maintenant et chercher de nouveaux événements';

  @override
  String get retryAction => 'Réessayer de charger la liste';

  @override
  String runEntryLabel(String status, String when, int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count étapes',
      one: '1 étape',
      zero: 'aucune étape',
    );
    return 'Exécution $status, $when, $_temp0';
  }

  @override
  String lastRun(String status) {
    return 'Dernière exécution : $status';
  }

  @override
  String get errorPasswordLength =>
      'Le mot de passe doit contenir entre 8 et 128 caractères.';

  @override
  String get errorValueRefused => 'Le serveur a refusé cette valeur.';

  @override
  String get stepTimer => 'Minuterie';

  @override
  String get languageLabel => 'Langue';

  @override
  String get pageDashboard => 'Tableau de bord';

  @override
  String get pageWorkflows => 'Workflows';

  @override
  String get pageServices => 'Services';

  @override
  String get pageLogs => 'Journaux';

  @override
  String get pageSettings => 'Paramètres';

  @override
  String get openMenu => 'Ouvrir le menu';

  @override
  String get pageEmpty => 'Rien ici pour le moment.';

  @override
  String get accountEmailUnavailable => 'L\'e-mail n\'a pas pu être chargé.';

  @override
  String get stepNewPullRequest => 'GitHub : nouvelle pull request';

  @override
  String get stepDailyTimer => 'Minuterie quotidienne';

  @override
  String get stepDiscordEmbed => 'Carte enrichie Discord';

  @override
  String get stepNtfyPriority => 'Notification ntfy prioritaire';

  @override
  String get stepNewNotionPage => 'Notion : nouvelle page';

  @override
  String get stepCreateNotionPage => 'Page Notion';

  @override
  String get workflowsSearch => 'Rechercher par nom';

  @override
  String get workflowsNoMatch => 'Aucune automatisation ne correspond.';

  @override
  String get filterAll => 'Toutes';

  @override
  String get filterActive => 'Actives';

  @override
  String get filterPaused => 'En pause';

  @override
  String get filterFailing => 'En échec';

  @override
  String get workflowTrigger => 'Déclencheur';

  @override
  String get workflowAlways => 'Toujours';

  @override
  String get workflowThen => 'Alors';

  @override
  String get workflowElse => 'Sinon';

  @override
  String get workflowNoAction => 'Aucune action.';

  @override
  String get workflowRuns => 'Exécutions';

  @override
  String get runNow => 'Exécuter maintenant';

  @override
  String get operatorEquals => 'est égal à';

  @override
  String get operatorNotEquals => 'est différent de';

  @override
  String get operatorContains => 'contient';

  @override
  String get operatorNotContains => 'ne contient pas';

  @override
  String get operatorStartsWith => 'commence par';

  @override
  String get operatorEndsWith => 'se termine par';

  @override
  String get operatorGreaterThan => 'est supérieur à';

  @override
  String get operatorLessThan => 'est inférieur à';

  @override
  String get operatorIsEmpty => 'est vide';

  @override
  String get operatorIsNotEmpty => 'n’est pas vide';
}

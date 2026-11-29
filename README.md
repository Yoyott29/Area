# AREA

AREA est une application qui relie des services entre eux : quand quelque chose se passe dans un service (une **action**, par exemple « je reçois un mail »), AREA déclenche automatiquement quelque chose dans un autre (une **réaction**, par exemple « envoyer un message sur Discord »). Tout fonctionne en arrière-plan, même quand tu n'es pas connecté.

Projet Epitech, en groupe. **État : phase de plan.** Le produit n'existe pas encore, ce dépôt contient pour l'instant les documents de décision et une petite exploration de code.

## Ce que fera le produit

- Un **serveur** qui surveille les services, déclenche les automatisations et garde l'historique des exécutions.
- Un **client web** pour créer, activer et suivre ses automatisations.
- Un **client mobile Android** pour consulter ses automatisations, les activer ou les désactiver, et voir les exécutions.
- Des services reliés par OAuth2 (Gmail, Google Drive, Discord, GitHub, Google Calendar) plus un minuteur interne.

## Stack choisie

| Couche | Choix |
| --- | --- |
| Serveur | ASP.NET Core (C#) |
| Base de données | PostgreSQL |
| Client web | Svelte 5 + Vite |
| Client mobile | Flutter (Android) |
| Lancement | Docker Compose |

Les raisons de ces choix, avec les alternatives comparées et l'accessibilité, sont dans `docs/choix-techniques.md`.

## Organisation du dépôt

```
docs/
  choix-techniques.md   comparaison des technologies et accessibilité
  prototype.html        prototype cliquable de la maquette (à ouvrir dans un navigateur)
explorations/
  web/                  mini-site Svelte : onglets Accueil, Services, Connexion, Automatisations
```

## Lancer l'exploration

```bash
cd explorations/web
npm install
npm run dev         # http://localhost:5173
```

Le bouton FR / EN est volontairement inactif : il montre que le multilingue est prévu.

## Organisation de l'équipe

Les tâches, leurs responsables et leurs dépendances sont suivies dans le **GitHub Project** du dépôt. Méthode : Kanban avec une itération d'une semaine, une relecture obligatoire par pull request, branche `main` protégée.

## Accessibilité

Les deux clients visent le niveau WCAG AA. Un rapport d'audit sera ajouté dans `docs/` avant le rendu final.

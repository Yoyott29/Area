# Sprint 1 : 30/11 → 04/12

**Objectif :** être prêts pour la mid-term : démo Docker qui tourne (serveur + client + db), architecture validée, squelettes du vrai projet lancés.
**Réunion :** vendredi 04/12

> Codes : **S** = Server, **F** = Flexible, **W** = Web, **M** = Mobile ([explication](README.md#les-codes-de-tâche)).

## Arthur P (back, S)

- [ ] **S1** : squelette du serveur ASP.NET, avec l'OpenAPI servi ([#2](https://github.com/Yoyott29/Area/issues/2))
- [ ] **S4** : interfaces des services, actions et réactions + registre qui génère `about.json` ([#5](https://github.com/Yoyott29/Area/issues/5))
- [ ] **Archi** : réunion d'équipe pour valider l'[architecture](../../architecture/area.md) et les 3 [décisions](../../architecture/decision-records/README.md) (Proposed → Accepted)
- [ ] **PR #11** : la faire relire et la merger
- [ ] **Soutenance** : préparer la partie « comment marchent les AREA »

## JB (flexible, F)

- [ ] **S2** : valider le [schéma de la base](../../architecture/database.md) et écrire les migrations EF Core ([#3](https://github.com/Yoyott29/Area/issues/3))
- [ ] **F1** : CI (build + tests automatiques sur chaque PR) et suppression des restes R-Type (`auto-version.yml`, `deploy.yml`)
- [ ] **F2** : Docker Compose à la racine (db, serveur, web)
- [ ] **F9** : endpoint `/health`

## Eliott (web, W)

- [ ] **W1** : squelette du client web Svelte (composants partagés, FR/EN)
- [ ] **Démo** : tester le bouton de la démo dans un vrai navigateur
- [ ] **Doc** : relire [frontend.md](../../tech/frontend.md) (section « Team factor », SvelteKit statique, Paraglide)
- [ ] **GitHub** : protéger la branche `main` (PR obligatoire, 1 review)

## Arthur V (mobile, M)

- [ ] **M1** : installer Flutter, tester la démo sur un vrai téléphone (APK buildé par Docker + TalkBack)
- [ ] **Doc** : noter la taille de l'APK et le temps de build dans [mobile.md](../../tech/mobile.md)
- [ ] **M2** : squelette de la vraie app Flutter, avec un écran « adresse du serveur »

## Tous

- [ ] Activer le hook : `git config core.hooksPath .githooks`
- [ ] Lire [HOWTOCONTRIBUTE.md](../../../HOWTOCONTRIBUTE.md). Nouvelle norme : `[A.PI] [branche] feat: message` (type en minuscule)
- [ ] Relire sa doc dans [docs/tech/](../../tech/)
- [ ] Répéter la démo : `cd explorations && cp .env.example .env && docker compose up --build`

## Bilan (rempli à la réunion du 04/12)

- Fait :
- Reporté au sprint 2 :
- Rétro (à garder / à changer) :

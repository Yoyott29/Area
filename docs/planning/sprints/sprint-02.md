# Sprint 2 : 07/12 → 11/12

**Objectif :** tout ce que la **Defense 2 (MVP)** demande. Toutes les parties se lancent avec `docker compose up --build`, et le workflow MVP tourne de bout en bout, testable sur le web **et** sur le mobile : nouvelle issue GitHub → si label « bug » : Discord + Gmail, sinon Discord seulement (1 trigger, 2 réactions, 1 condition).
**Réunion :** vendredi 11/12 (répétition de la soutenance)

> Codes : **S** = Server, **F** = Flexible, **W** = Web, **M** = Mobile ([explication](README.md#les-codes-de-tâche)).
> 🔴 = **obligatoire** pour la Defense 2 (label `important` sur le GitHub Project). Sans ces tâches, le MVP n'est pas validé : elles passent avant tout le reste.
> Les tâches en *bonus* sont faites seulement si le reste est fini.

## Ce que la Defense 2 demande

| Exigence | Type | Tâches |
| --- | --- | --- |
| Toutes les parties fonctionnent et se lancent | 🔴 obligatoire | S2, F2, W1, M2, M5 |
| Un workflow complet, testable sur le web et le mobile | 🔴 obligatoire | S3, S5, S7, F4, F5, F6, F7, F10, W2, W5, W6, W7, M4, M8 |
| Déploiement reproductible : n'importe qui lance avec les mêmes commandes | attendu | F2, M5, test sur un clone propre |
| Workflow avec 1 trigger, au moins 2 réactions et 1 condition | attendu | le workflow MVP (S7, F7, F10) |
| Première doc technique de l'architecture centrale (organisation des parties et pourquoi) | attendu | Archi |
| Plan mis à jour + analyse écrite des changements depuis la Defense Plan | attendu | Plan ([#47](https://github.com/Yoyott29/Area/issues/47)) |
| Progression **démontrable** sur au moins 1/3 des points du catalogue | attendu | ENG-EXT, SYS-HEALTH, SEC-DEPS, ENG-ADR (voir plus bas) |
| Sélection révisée des features additionnelles (dernière fois, ensuite figée) | optionnel | décision à la réunion du 11/12 |

## Jalons de la semaine

- **Lundi 07/12** : base de données migrée et `docker compose up --build` lance db + serveur + web depuis la racine.
- **Mardi 08/12** : OpenAPI stable (auth, workflows, services). Les clients codent contre elle.
- **Mercredi 09/12** : une issue GitHub envoie un message Discord (sans le moteur). L'APK sort du Docker Compose.
- **Jeudi 10/12** : workflow MVP complet (condition + Gmail), créé depuis le web, visible et testable sur le mobile.
- **Vendredi 11/12** : test sur un clone propre, docs rendues, répétition de la soutenance.

## Arthur P (back, S)

- [ ] 🔴 **S3** : inscription, confirmation de compte, connexion ([#4](https://github.com/Yoyott29/Area/issues/4))
- [ ] 🔴 **S5** : sauvegarder et valider les workflows ([#6](https://github.com/Yoyott29/Area/issues/6))
- [ ] 🔴 **S7** : moteur : exécuter les nodes, condition, historique des exécutions ([#8](https://github.com/Yoyott29/Area/issues/8))
- [ ] 🔴 **F6** : `about.json` depuis le registre ([#31](https://github.com/Yoyott29/Area/issues/31)) : repris de JB, c'est la suite directe de S4
- [ ] **Archi** : valider l'[architecture](../../architecture/area.md) et les 3 [ADRs](../../architecture/decision-records/README.md) en équipe (Proposed → Accepted), puis mettre `area.md` à jour avec ce qui est vraiment codé : comment les parties s'organisent et pourquoi ([#13](https://github.com/Yoyott29/Area/issues/13))
- [ ] **Plan** : roadmap mise à jour + analyse écrite des changements depuis la Defense Plan ([#47](https://github.com/Yoyott29/Area/issues/47))
- [ ] **ENG-EXT** : preuve démontrable : Discord et Gmail ajoutés sans toucher au moteur (diff ou test qui le montre)

## JB (flexible, F)

- [ ] 🔴 **S2** : valider le [schéma de la base](../../architecture/database.md) et écrire les migrations EF Core ([#3](https://github.com/Yoyott29/Area/issues/3)) : **lundi**, tout le back en dépend
- [ ] 🔴 **F2** : Docker Compose à la racine (db, serveur, web, build de l'APK) + `.env.example` ([#17](https://github.com/Yoyott29/Area/issues/17))
- [ ] 🔴 **F4** : connexion OAuth2 + stockage des tokens ([#29](https://github.com/Yoyott29/Area/issues/29))
- [ ] 🔴 **F5** : hook runner sans double déclenchement ([#30](https://github.com/Yoyott29/Area/issues/30))
- [ ] 🔴 **F7** : connecteurs GitHub + Discord ([#32](https://github.com/Yoyott29/Area/issues/32))
- [ ] 🔴 **F10** : connecteur Gmail ([#34](https://github.com/Yoyott29/Area/issues/34))
- [ ] **F9** : endpoint `/health` qui dit quelle dépendance est en panne, SYS-HEALTH ([#18](https://github.com/Yoyott29/Area/issues/18))
- [ ] Créer les utilisateurs de test Google OAuth2 **dès lundi** (sinon Gmail bloque tout)
- [ ] *Bonus* **F11** : commencer SEC-CRYPTO, tokens chiffrés en base ([#35](https://github.com/Yoyott29/Area/issues/35))

## Eliott (web, W)

- [ ] 🔴 **W1** : squelette du client web Svelte (composants partagés, FR/EN) ([#19](https://github.com/Yoyott29/Area/issues/19))
- [ ] 🔴 **W2** : écrans inscription / connexion + client API généré depuis l'OpenAPI ([#36](https://github.com/Yoyott29/Area/issues/36))
- [ ] 🔴 **W5** : écran des services, connexion OAuth2 ([#39](https://github.com/Yoyott29/Area/issues/39))
- [ ] 🔴 **W6** : builder When / Only if / Then, au moins de quoi créer le workflow MVP ([#40](https://github.com/Yoyott29/Area/issues/40))
- [ ] 🔴 **W7** : liste des automatisations + exécutions, pour voir que le workflow a tourné ([#41](https://github.com/Yoyott29/Area/issues/41))
- [ ] **F1** : CI (build + tests sur chaque PR) ([#16](https://github.com/Yoyott29/Area/issues/16)) : repris de JB, W4 en dépend
- [ ] **W4** : scan des dépendances qui bloque la PR en CI, SEC-DEPS ([#38](https://github.com/Yoyott29/Area/issues/38))
- [ ] **W3** : ADRs, ENG-ADR : les 3 passent en Accepted après la validation de l'archi ([#37](https://github.com/Yoyott29/Area/issues/37))

## Arthur V (mobile, M)

- [ ] 🔴 **M2** : squelette de l'app Flutter, écran « adresse du serveur » + écran de connexion ([#25](https://github.com/Yoyott29/Area/issues/25))
- [ ] 🔴 **M5** : APK buildé par Docker Compose, à prouver **dès mercredi** ([#45](https://github.com/Yoyott29/Area/issues/45))
- [ ] 🔴 **M4** : liste des automatisations (on/off) + exécutions ([#44](https://github.com/Yoyott29/Area/issues/44)) : le FR/EN peut attendre le sprint 3
- [ ] 🔴 **M8** : version minimale du builder : créer le workflow MVP depuis le mobile ([#59](https://github.com/Yoyott29/Area/issues/59)) : la version complète au sprint 3
- [ ] **M6** : script de démo du MVP ([#46](https://github.com/Yoyott29/Area/issues/46))
- [ ] *Bonus* **M7** : écran des services, connexion OAuth2 ([#58](https://github.com/Yoyott29/Area/issues/58)) : pour le MVP, les services peuvent être connectés depuis le web

## Tous

- [ ] 🔴 **Clone propre** : jeudi, un membre clone le repo sur une machine vierge, suit le README et lance `docker compose up --build` : serveur, web et APK doivent marcher sans aucune étape manuelle
- [ ] 🔴 **Démo** : jeudi soir, le workflow MVP testé en entier depuis le web **et** depuis le mobile (issue avec et sans label « bug »)
- [ ] **Soutenance** : préparer la Defense 2, chacun explique sa contribution ([#49](https://github.com/Yoyott29/Area/issues/49))
- [ ] **Features additionnelles** : à la réunion du 11/12, décider la sélection finale (voir plus bas) et mettre à jour [additional-features.md](../../additional-features.md)
- [ ] Chaque PR ajoute ses tests (pas de « tests à la fin ») : prépare F15 ([#55](https://github.com/Yoyott29/Area/issues/55))

## Catalogue : progression à montrer

Il faut une progression **démontrable** (on la montre en live, pas seulement « c'est commencé ») sur au moins 1/3 des points choisis : 4 points sur 11 (3 sur 9 si on sort ENG-RETRY).

| Feature | Pts | Ce qu'on montre à la Defense 2 | Tâche |
| --- | --- | --- | --- |
| ENG-EXT | 2 | Discord et Gmail ajoutés sans modifier le moteur, `about.json` généré | S4 (fait), F6, F7, F10 |
| SYS-HEALTH | 1 | `/health` passe en erreur quand on coupe la base | F9 |
| SEC-DEPS | 1 | une PR avec une dépendance vulnérable est bloquée par la CI | F1, W4 |
| ENG-ADR | 1 | les 3 ADRs en Accepted, dont celui sur le moteur | W3 |

**Total : 5 points** (marge de 1). SEC-CRYPTO (F11) en bonus pour en avoir plus.

**Sélection révisée (optionnel) :** c'est la dernière fois qu'on peut la changer. Proposition : **sortir ENG-RETRY** (2 points) et garder 9 points finis (ENG-EXT, SEC-CRYPTO, SYS-HEALTH, SEC-AUTH, SEC-DEPS, ENG-ADR). Une feature à moitié faite rapporte 0 point. À trancher le 11/12.

## Points d'attention

- **Le back est le goulot.** S2 (lundi) bloque S3, S5 et S7 ; F4 (OAuth2) bloque F7, F10 et W5. À vérifier chaque matin.
- JB a 6 tâches obligatoires : F1 est passé à Eliott. Si le back prend du retard mercredi, un des clients (Eliott ou Arthur V) prend le connecteur Discord (un simple webhook).
- Le mobile doit tester le workflow, pas seulement l'afficher : M8 en version minimale est obligatoire, la version complète attend le sprint 3.
- Si l'APK ne sort pas du Docker Compose mercredi, le builder hors Docker pour ne pas bloquer, et documenter le contournement (risque de la roadmap).

## Bilan (rempli à la réunion du 11/12)

- Fait :
- Reporté au sprint 3 :
- Rétro (à garder / à changer) :

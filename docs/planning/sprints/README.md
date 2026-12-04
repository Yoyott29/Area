# Sprints

On travaille en **sprints d'une semaine**, du lundi au vendredi, avec une **réunion le vendredi**.

Un fichier par sprint : `sprint-01.md`, `sprint-02.md`… Chacun coche ses tâches (`- [x]`) au fur et à mesure et pousse la mise à jour avec sa PR.

| Sprint | Dates | Objectif |
| --- | --- | --- |
| [Sprint 1](sprint-01.md) | 30/11 → 04/12 | Préparer la mid-term : démo Docker, archi validée, squelettes |
| [Sprint 2](sprint-02.md) | 07/12 → 11/12 | Tout pour la Defense 2 (MVP) : tout se lance, workflow MVP testable sur le web et le mobile |

## Les codes de tâche

Ils viennent de la [roadmap](../roadmap.md) : une lettre pour le rôle, puis le numéro de la tâche dans ce rôle.

| Lettre | Rôle | Qui |
| --- | --- | --- |
| **S** | Server (back) | Arthur P |
| **F** | Flexible (serveur, db, CI, Docker) | JB |
| **W** | Web | Eliott |
| **M** | Mobile | Arthur V |

## La réunion du vendredi (30 min)

1. **Revue du sprint (10 min)** : chacun montre ce qui est fini (démo si possible), on coche ce qui est fait.
2. **Rétro (10 min)** : ce qui a marché, ce qui a bloqué, une chose à changer pour le prochain sprint.
3. **Planification (10 min)** : on crée le fichier du sprint suivant, on reporte les tâches non finies, chacun choisit ses tâches dans la roadmap.

## Une tâche est finie quand

- [ ] le code est mergé sur `main` via une PR relue par 1 personne ;
- [ ] la CI est verte ;
- [ ] la doc est à jour si besoin (OpenAPI, `docs/`) ;
- [ ] pour une interface : testée au clavier / lecteur d'écran.

## Modèle pour un nouveau sprint

```markdown
# Sprint N : JJ/MM → JJ/MM

**Objectif :** ...
**Réunion :** vendredi JJ/MM

## Arthur P (back, S)
- [ ] **Sx** : ...

## JB (flexible, F)
- [ ] **Fx** : ...

## Eliott (web, W)
- [ ] **Wx** : ...

## Arthur V (mobile, M)
- [ ] **Mx** : ...

## Bilan (rempli à la réunion)
- Fait :
- Reporté au sprint suivant :
- Rétro (à garder / à changer) :
```

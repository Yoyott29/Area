# AREA

Application qui relie des services : quand une **action** se produit dans un service (ex. nouvelle issue GitHub), AREA déclenche une **réaction** dans un autre (ex. message Discord), même quand personne n'est connecté.

Projet Epitech. **État : phase de plan.**

## Stack

| Couche | Choix |
| --- | --- |
| Serveur | ASP.NET Core (C#) |
| Base de données | PostgreSQL |
| Web | Svelte 5 + Vite |
| Mobile | Flutter (Android) |
| Lancement | Docker Compose |

## Dépôt

```
docs/
  choix-techniques.md      choix techniques et accessibilité
  tech/                    comparaison par couche (web, serveur, base, mobile)
  additional-features.md   features additionnelles choisies
  planning/roadmap.md      rôles, services, tâches, planning
  maquette.pdf             maquette
explorations/web/          mini-projet Svelte
```

## Lancer l'exploration

```bash
cd explorations/web
npm install
npm run dev   # http://localhost:5173
```

# AREA

Application qui relie des services : quand une **action** se produit dans un service (ex. nouvelle issue GitHub), AREA déclenche une **réaction** dans un autre (ex. message Discord), même quand personne n'est connecté.

Projet Epitech. **État : exploration terminée, démarrage du MVP.**

## Stack

| Couche | Choix | Pourquoi (détail dans [docs/choix-techniques.md](docs/choix-techniques.md)) |
| --- | --- | --- |
| Serveur | ASP.NET Core 10 (C#) | Sécurité et tâches de fond intégrées, déjà pratiqué dans l'équipe |
| Base de données | PostgreSQL | Contraintes d'unicité (anti-doublon), `jsonb`, déjà connu de tous |
| Web | Svelte 5 + Vite | Warnings d'accessibilité à la compilation, code proche du HTML |
| Mobile | Flutter (Android) | Une seule base de code, plus simple pour une équipe qui n'a jamais fait de mobile |
| Lancement | Docker Compose | Un seul `docker compose up` pour tout lancer |

## Démo (soutenance)

```bash
cd explorations
cp .env.example .env
docker compose up --build                     # db + serveur (8080) + client web (8081)
docker compose --profile mobile up --build    # + build de l'APK → http://localhost:8081/client.apk
```

Détail et script de démo : [explorations/README.md](explorations/README.md). Sans Docker : `bash start.sh`.

## Dépôt

```
docs/
  choix-techniques.md        résumé des choix techniques + accessibilité
  tech/                      comparaison détaillée par couche (critères, benchmarks, libs, équipe)
  architecture/area.md       fonctionnement des AREA, architecture, format JSON
  architecture/database.md   schéma de la base (proposition) + SQL testé
  architecture/decision-records/   décisions d'architecture (01, 02, 03)
  additional-features.md     features additionnelles choisies
  planning/roadmap.md        rôles, services, tâches, planning
  planning/sprints/          sprints d'une semaine (tâches à cocher, réunion le vendredi)
  maquette.pdf               maquette
explorations/                démo server + web + db + mobile (Docker Compose)
explorations/area-format/    exemples JSON : workflow, JSON Schema, about.json
explorations/db/schema.sql   schéma SQL proposé (testé sur Postgres 17)
explorations/benchmarks/     scripts des benchmarks cités dans docs/tech
HOWTOCONTRIBUTE.md           commits, branches, PR, workflow
```

## Contribuer

Lire [HOWTOCONTRIBUTE.md](HOWTOCONTRIBUTE.md) avant le premier commit (norme de commit vérifiée par un hook).

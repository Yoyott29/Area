# AREA

Application qui relie des services : quand une **action** se produit dans un service (ex. nouvelle issue GitHub), AREA déclenche une **réaction** dans un autre (ex. message Discord), même quand personne n'est connecté.

Projet Epitech. **État : exploration terminée, démarrage du MVP.**

## Stack

| Couche | Choix | Pourquoi (détail dans [technical choices](documentation/AREA/src/routes/developer/technical-choices/+page.svelte)) |
| --- | --- | --- |
| Serveur | ASP.NET Core 10 (C#) | Sécurité et tâches de fond intégrées, déjà pratiqué dans l'équipe |
| Base de données | PostgreSQL | Contraintes d'unicité (anti-doublon), `jsonb`, déjà connu de tous |
| Web | Svelte 5 + Vite | Warnings d'accessibilité à la compilation, code proche du HTML |
| Mobile | Flutter (Android) | Une seule base de code, plus simple pour une équipe qui n'a jamais fait de mobile |
| Lancement | Docker Compose | Un seul `docker compose up` pour tout lancer |

## Lancer

Depuis la racine d'un clone :

```bash
cp .env.example .env          # identifiants de la base (fichier ignoré par Git)
docker compose up --build     # db + serveur (8080) + client web (8081)
curl localhost:8080/health    # autre terminal ; les migrations passent avant la 1re réponse
```

Le service `web` construit pour l'instant le client d'exploration (`explorations/web`) en attendant le vrai client web ; ce qu'il devra fournir est décrit dans [docker-compose.yml](docker-compose.yml). Arrêt : `docker compose down` (`-v` efface aussi la base).

## Démo d'exploration (soutenance)

```bash
cd explorations
cp .env.example .env
docker compose up --build                     # db + serveur (8080) + client web (8081)
docker compose --profile mobile up --build    # + build de l'APK → http://localhost:8081/client.apk
```

Détail et script de démo : [explorations/README.md](explorations/README.md). Sans Docker : `bash start.sh`.

## Dépôt

```
documentation/
  maquette.pdf               maquette
  AREA/src/routes/developer/  documentation Svelte des choix, architecture, roadmap et sprints
explorations/                démo server + web + db + mobile (Docker Compose)
explorations/area-format/    exemples JSON : workflow, JSON Schema, about.json
explorations/db/schema.sql   schéma SQL proposé (testé sur PostgreSQL 19)
explorations/benchmarks/     scripts des benchmarks cités dans la documentation
HOWTOCONTRIBUTE.md           commits, branches, PR, workflow
```

## Contribuer

Lire [HOWTOCONTRIBUTE.md](HOWTOCONTRIBUTE.md) avant le premier commit (norme de commit vérifiée par un hook).

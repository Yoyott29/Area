# AREA

Application qui relie des services : quand une **action** se produit dans un service (ex. nouvelle issue GitHub), AREA déclenche une **réaction** dans un autre (ex. message Discord), même quand personne n'est connecté.

Projet Epitech. **État : MVP en cours.** L'API (comptes, AREA, historique des exécutions), le moteur (planificateur et exécution des réactions) et la connexion OAuth2 des services existent ; le catalogue compte 4 services (Timer, GitHub, Discord, ntfy).

## Stack

| Couche | Choix | Pourquoi (détail dans [technical choices](documentation/AREA/src/routes/developer/technical-choices/+page.svelte)) |
| --- | --- | --- |
| Serveur | ASP.NET Core 10 (C#) | Sécurité et tâches de fond intégrées, déjà pratiqué dans l'équipe |
| Base de données | PostgreSQL | Contraintes d'unicité (anti-doublon), `jsonb`, déjà connu de tous |
| Web | SvelteKit + Svelte 5 + JavaScript + Paraglide | Composants partagés et interface FR/EN |
| Mobile | Flutter (Android) | Une seule base de code, plus simple pour une équipe qui n'a jamais fait de mobile |
| Lancement | Docker Compose | Un seul `docker compose up` pour tout lancer |

## Lancer

Depuis la racine d'un clone :

```bash
cp .env.example .env          # identifiants et clés de démo, prêts à l'emploi (fichier ignoré par Git)
docker compose up --build     # db + serveur (8080) + client web (8081)
curl localhost:8080/health    # autre terminal ; les migrations passent avant la 1re réponse
```

**Trois variables changent ce que la stack peut faire.** `.env.example` en livre des valeurs de démo qui
fonctionnent telles quelles ; sur une machine joignable par d'autres, régénérez-les, elles sont publiées
dans Git avec le dépôt.

- `TOKEN_ENCRYPTION_KEY` chiffre les tokens OAuth des services connectés (#35). `docker compose` refuse
  de tourner tant qu'elle est vide — sur un `.env` écrit avant son apparition aussi, ce que rencontre un
  `git pull` sur un vieux dépôt : ajoutez la ligne, la stack démarre. Elle ne doit jamais être perdue ni
  changer en cours de route, sinon tous les comptes reliés doivent être re-connectés. Elle se sauvegarde
  à part de la base, et doit se décoder en exactement 32 octets : un placeholder tapé à la main n'est pas
  une clé.
- `JWT_SECRET` signe les jetons de connexion. Vide : une clé est tirée au hasard à chaque démarrage, donc
  **tout le monde est déconnecté à chaque redémarrage**, au milieu d'une démo comme ailleurs. Le serveur
  le dit dans ses logs au lieu de laisser le symptôme arriver seul.
- `GITHUB_TOKEN` authentifie les appels à l'API GitHub. Vide : ils sont anonymes et plafonnés à
  **60 par heure pour toute la stack**, ce qu'un seul workflow au timer d'une minute consomme ; le
  déclencheur échoue alors en disant « GitHub asked to slow down ». Un token sans scope lit les dépôts
  publics, ce que la démo demande. Le serveur le dit aussi au démarrage.

Connexion OAuth2 (#29) : `GET /connections/{serviceId}/start` (avec le bearer token) renvoie en JSON l'URL d'autorisation du fournisseur (pas de 302 : un navigateur ne peut pas envoyer l'en-tête `Authorization`, c'est donc le client qui ouvre l'URL). Le fournisseur revient sur `GET /connections/callback`, qui échange le code (PKCE S256), chiffre et enregistre les tokens. Le fournisseur `google` (service `gmail`) s'active avec `GOOGLE_OAUTH_CLIENT_ID`, `GOOGLE_OAUTH_CLIENT_SECRET` et `GOOGLE_OAUTH_REDIRECT_URI` dans `.env` ; vides, la stack démarre sans fournisseur. Un autre fournisseur se déclare sous `Area:OAuth:<nom>:*` (URLs comprises, voir `OAuthProviders`).

Le service `web` construit le vrai client SvelteKit de `src/web-client/` et le sert sur le port **8081**. L'URL de l'API visible par le navigateur est configurée avec `PUBLIC_API_URL` dans `.env` (par défaut `http://localhost:8080`). Si le navigateur est sur une autre machine, remplace `localhost` par l'adresse IP de la machine Docker puis reconstruis l'image web. Arrêt : `docker compose down` (`-v` efface aussi la base).

## Application Android (APK)

L'APK est construit par Docker, à la demande (le premier build télécharge Flutter et le SDK Android : plusieurs minutes et quelques Go) :

```bash
docker compose --profile mobile up --build    # en plus de db, serveur et web
```

- Le service `client_mobile` compile `mobile/` en release avec une version de Flutter figée (`mobile/Dockerfile`) et sert le fichier sur **http://localhost:8082/client.apk** (`APK_PORT` dans `.env` change le port).
- Sur un téléphone Android connecté au même réseau que la machine : ouvrir `http://<IP de la machine>:8082/`, télécharger `client.apk`, autoriser l'installation, puis saisir dans l'app l'adresse du serveur `http://<IP de la machine>:8080`.
- Pour récupérer le fichier : `docker compose --profile mobile cp client_mobile:/usr/share/nginx/html/client.apk .`
- APK plus léger pour un téléphone seulement (environ 16 Mo au lieu de 51 Mo) : `docker compose --profile mobile build --build-arg TARGET_PLATFORM=android-arm64 client_mobile`. Il ne tourne pas sur l'émulateur x86_64.

Détails de l'app : [mobile/README.md](mobile/README.md).

## Démo d'exploration (soutenance)

```bash
cd explorations
cp .env.example .env
docker compose up --build                     # db + serveur (8080) + client web (8081)
docker compose --profile mobile up --build    # + build de l'APK → http://localhost:8081/client.apk (servi par client_web de la démo ; 8082 dans la stack de la racine)
```

Détail et script de démo : [explorations/README.md](explorations/README.md). Sans Docker, depuis la racine du dépôt (le script n'est pas dans `explorations/`) : `bash start.sh`.

## Client web

Le client web du MVP se trouve dans [`src/web-client/`](src/web-client/). C'est une application SvelteKit en JavaScript avec des composants partagés et des messages français/anglais gérés par Paraglide. Son écran actuel est un squelette de démonstration (Quand / Si / Alors) ; l'authentification et les appels à l'API restent à intégrer.

```bash
cd src/web-client
npm ci
npm run dev       # serveur de développement
npm run check     # vérification Svelte
npm run build     # build de production
```

La démo d'exploration dans `explorations/web/` reste séparée du nouveau client MVP.

## Dépôt

```
documentation/
  maquette.pdf               maquette
  AREA/src/routes/developer/  documentation Svelte des choix, architecture, roadmap et sprints
src/web-client/              client SvelteKit du MVP (JavaScript, Paraglide FR/EN)
explorations/                démo server + web + db + mobile (Docker Compose)
explorations/area-format/    exemples JSON : workflow, JSON Schema, about.json
explorations/db/schema.sql   schéma SQL proposé (testé sur PostgreSQL 19)
explorations/benchmarks/     scripts des benchmarks cités dans la documentation
HOWTOCONTRIBUTE.md           commits, branches, PR, workflow
```

## Contribuer

Lire [HOWTOCONTRIBUTE.md](HOWTOCONTRIBUTE.md) avant le premier commit (norme de commit vérifiée par un hook).

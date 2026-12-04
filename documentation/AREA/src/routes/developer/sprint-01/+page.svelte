<svelte:head>
  <title>Sprint 1 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-1-3011-0412">Sprint 1 : 30/11 → 04/12</h1>
<p><strong>Objectif :</strong> être prêts pour la mid-term : démo Docker qui tourne (serveur + client + db), architecture validée, squelettes du vrai projet lancés.
<strong>Réunion :</strong> vendredi 04/12</p>
<blockquote>
<p>Codes : <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#les-codes-de-t%C3%A2che">explication</a>).</p>
</blockquote>
<h2 id="arthur-p-back-s">Arthur P (back, S)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S1</strong> : squelette du serveur ASP.NET, avec l’OpenAPI servi (<a
  href="https://github.com/Yoyott29/Area/issues/2"
  rel="nofollow"
>#2</a>)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>S4</strong> : interfaces des services, actions et réactions + registre qui génère <code>about.json</code> (<a href="https://github.com/Yoyott29/Area/issues/5" rel="nofollow">#5</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Archi</strong> : réunion d’équipe pour valider l’<a
  href="/developer/architecture"
>architecture</a> et les 3 <a href="/developer/decisions">décisions</a> (Proposed → Accepted)</li>
<li class="task-list-item"><input type="checkbox" checked disabled> <strong>PR #11</strong> : la faire relire et la merger</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Soutenance</strong> : préparer la partie « comment marchent les AREA »</li>
</ul>
<h2 id="jb-flexible-f">JB (flexible, F)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>S2</strong> : valider le <a href="/developer/database">schéma de la base</a> et écrire les migrations EF Core (<a
  href="https://github.com/Yoyott29/Area/issues/3"
  rel="nofollow"
>#3</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F1</strong> : CI (build + tests automatiques sur chaque PR) et suppression des restes R-Type (<code>auto-version.yml</code>, <code>deploy.yml</code>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F2</strong> : Docker Compose à la racine (db, serveur, web)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F9</strong> : endpoint <code>/health</code></li>
</ul>
<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>W1</strong> : squelette du client web Svelte (composants partagés, FR/EN)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Démo</strong> : tester le bouton de la démo dans un vrai navigateur</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Doc</strong> : relire <a href="/developer/frontend">frontend.md</a> (section « Team factor », SvelteKit statique, Paraglide)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>GitHub</strong> : protéger la branche <code>main</code> (PR obligatoire, 1 review)</li>
</ul>
<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> <strong>M1</strong> : installer Flutter, tester la démo sur un vrai téléphone (APK buildé par Docker + TalkBack)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Doc</strong> : noter la taille de l’APK et le temps de build dans <a
  href="/developer/mobile"
>mobile.md</a></li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M2</strong> : squelette de la vraie app Flutter, avec un écran « adresse du serveur »</li>
</ul>
<h2 id="tous">Tous</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> Activer le hook : <code>git config core.hooksPath .githooks</code></li>
<li class="task-list-item"><input type="checkbox" disabled> Lire <a
  href="https://github.com/Yoyott29/Area/blob/main/HOWTOCONTRIBUTE.md"
>HOWTOCONTRIBUTE.md</a>. Norme : <code>[A.PI] [branche] Feat: message</code> (type avec une majuscule)</li>
<li class="task-list-item"><input type="checkbox" disabled> Relire sa doc dans <a
  href="https://github.com/Yoyott29/Area/tree/main/documentation/tech/"
>docs/tech/</a></li>
<li class="task-list-item"><input type="checkbox" disabled> Répéter la démo : <code>cd explorations && cp .env.example .env && docker compose up --build</code></li>
</ul>
<h2 id="bilan-rempli-à-la-réunion-du-0412">Bilan (rempli à la réunion du 04/12)</h2>
<ul>
<li>Fait :</li>
<li>Reporté au sprint 2 :</li>
<li>Rétro (à garder / à changer) :</li>
</ul>
</article>

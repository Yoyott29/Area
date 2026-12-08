<svelte:head>
  <title>Sprint 2 - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprint-2-0712-1112">Sprint 2 : 07/12 → 11/12</h1>
<p><strong>Objectif :</strong> tout ce que la <strong>Defense 2 (MVP)</strong> demande. Toutes les parties se lancent avec <code>docker compose up --build</code>, et le workflow MVP tourne de bout en bout, testable sur le web <strong>et</strong> sur le mobile : nouvelle issue GitHub → si label « bug » : Discord + Gmail, sinon Discord seulement (1 trigger, 2 réactions, 1 condition).
<strong>Réunion :</strong> vendredi 11/12 (répétition de la soutenance)</p>
<blockquote>
<p>Codes : <strong>S</strong> = Server, <strong>F</strong> = Flexible, <strong>W</strong> = Web, <strong>M</strong> = Mobile (<a href="/developer/sprints#les-codes-de-t%C3%A2che">explication</a>).<br>
🔴 = <strong>obligatoire</strong> pour la Defense 2. Sans ces tâches, le MVP n'est pas validé. Les tâches en <em>bonus</em> sont faites seulement si le reste est fini.</p>
</blockquote>

<h2 id="ce-que-la-defense-2-demande">Ce que la Defense 2 demande</h2>
<table>
<thead><tr><th>Exigence</th><th>Type</th><th>Tâches</th></tr></thead>
<tbody>
<tr><td>Toutes les parties fonctionnent et se lancent</td><td>🔴 obligatoire</td><td>S2, F2, W1, W11, M2, M5</td></tr>
<tr><td>Un workflow complet, testable sur le web et le mobile</td><td>🔴 obligatoire</td><td>S3, S5, S7, S12, F4, F5, F6, F7, F10, W2, W5, W6, W7, M4, M8</td></tr>
<tr><td>Déploiement reproductible : n'importe qui lance avec les mêmes commandes</td><td>attendu</td><td>F2, M5, test sur un clone propre</td></tr>
<tr><td>Workflow avec 1 trigger, au moins 2 réactions et 1 condition</td><td>attendu</td><td>workflow MVP (S7, F7, F10)</td></tr>
<tr><td>Première doc technique de l'architecture centrale</td><td>attendu</td><td>Archi</td></tr>
<tr><td>Plan mis à jour + analyse des changements depuis la Defense Plan</td><td>attendu</td><td>Plan</td></tr>
<tr><td>Progression démontrable sur au moins 1/3 des points du catalogue</td><td>attendu</td><td>ENG-EXT, SYS-HEALTH, SEC-DEPS, ENG-ADR</td></tr>
<tr><td>Sélection révisée des features additionnelles</td><td>optionnel</td><td>décision à la réunion du 11/12</td></tr>
</tbody>
</table>

<h2 id="jalons-de-la-semaine">Jalons de la semaine</h2>
<ul>
<li><strong>Lundi 07/12 :</strong> base de données migrée et <code>docker compose up --build</code> lance db + serveur + web depuis la racine.</li>
<li><strong>Mardi 08/12 :</strong> OpenAPI stable (auth, workflows, services). Les clients codent contre elle.</li>
<li><strong>Mercredi 09/12 :</strong> une issue GitHub envoie un message Discord (sans le moteur). L'APK sort du Docker Compose.</li>
<li><strong>Jeudi 10/12 :</strong> workflow MVP complet (condition + Gmail), créé depuis le web, visible et testable sur le mobile.</li>
<li><strong>Vendredi 11/12 :</strong> test sur un clone propre, docs rendues, répétition de la soutenance.</li>
</ul>

<h2 id="arthur-p-back-s">Arthur P (back, S)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>S3</strong> : inscription, confirmation de compte, connexion (<a href="https://github.com/Yoyott29/Area/issues/4" rel="nofollow">#4</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>S5</strong> : sauvegarder et valider les workflows (<a href="https://github.com/Yoyott29/Area/issues/6" rel="nofollow">#6</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>S7</strong> : moteur : exécuter les nodes, condition, historique des exécutions (<a href="https://github.com/Yoyott29/Area/issues/8" rel="nofollow">#8</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>S12</strong> : politique CORS sur le serveur, sinon le navigateur bloque les appels du client web (<code>:8081</code>) vers l'API (<code>:8080</code>) (<a href="https://github.com/Yoyott29/Area/issues/81" rel="nofollow">#81</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F6</strong> : <code>about.json</code> depuis le registre (<a href="https://github.com/Yoyott29/Area/issues/31" rel="nofollow">#31</a>) : reprise de JB, suite directe de S4</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Archi</strong> : valider <a href="/developer/architecture">l'architecture</a> et les <a href="/developer/decisions">ADRs</a> en équipe, puis mettre l'architecture à jour avec ce qui est réellement codé (<a href="https://github.com/Yoyott29/Area/issues/13" rel="nofollow">#13</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Plan</strong> : roadmap mise à jour + analyse des changements depuis la Defense Plan (<a href="https://github.com/Yoyott29/Area/issues/47" rel="nofollow">#47</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>ENG-EXT</strong> : preuve démontrable : Discord et Gmail ajoutés sans toucher au moteur</li>
</ul>

<h2 id="jb-flexible-f">JB (flexible, F)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>S2</strong> : valider <a href="/developer/database">le schéma de la base</a> et écrire les migrations EF Core (<a href="https://github.com/Yoyott29/Area/issues/3" rel="nofollow">#3</a>) : lundi, tout le back en dépend</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F2</strong> : Docker Compose à la racine (db, serveur, web, build de l'APK) + <code>.env.example</code> (<a href="https://github.com/Yoyott29/Area/issues/17" rel="nofollow">#17</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F4</strong> : connexion OAuth2 + stockage des tokens (<a href="https://github.com/Yoyott29/Area/issues/29" rel="nofollow">#29</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F5</strong> : hook runner sans double déclenchement (<a href="https://github.com/Yoyott29/Area/issues/30" rel="nofollow">#30</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F7</strong> : connecteurs GitHub + Discord (<a href="https://github.com/Yoyott29/Area/issues/32" rel="nofollow">#32</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>F10</strong> : connecteur Gmail (<a href="https://github.com/Yoyott29/Area/issues/34" rel="nofollow">#34</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled checked> <strong>F9</strong> : endpoint <code>/health</code> qui dit quelle dépendance est en panne, SYS-HEALTH (<a href="https://github.com/Yoyott29/Area/issues/18" rel="nofollow">#18</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> Créer les utilisateurs de test Google OAuth2 dès lundi</li>
<li class="task-list-item"><input type="checkbox" disabled> <em>Bonus</em> <strong>F11</strong> : commencer SEC-CRYPTO, tokens chiffrés en base (<a href="https://github.com/Yoyott29/Area/issues/35" rel="nofollow">#35</a>)</li>
</ul>

<h2 id="eliott-web-w">Eliott (web, W)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W1</strong> : squelette du client web Svelte (composants partagés, FR/EN) (<a href="https://github.com/Yoyott29/Area/issues/19" rel="nofollow">#19</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W2</strong> : écrans inscription / connexion + client API généré depuis l'OpenAPI (<a href="https://github.com/Yoyott29/Area/issues/36" rel="nofollow">#36</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W5</strong> : écran des services, connexion OAuth2 (<a href="https://github.com/Yoyott29/Area/issues/39" rel="nofollow">#39</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W6</strong> : builder When / Only if / Then, au moins de quoi créer le workflow MVP (<a href="https://github.com/Yoyott29/Area/issues/40" rel="nofollow">#40</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W7</strong> : liste des automatisations + exécutions (<a href="https://github.com/Yoyott29/Area/issues/41" rel="nofollow">#41</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>W11</strong> : servir le vrai client (<code>src/web-client</code>) dans Docker Compose, à la place du client d'exploration (<a href="https://github.com/Yoyott29/Area/issues/80" rel="nofollow">#80</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>F1</strong> : CI (build + tests sur chaque PR) (<a href="https://github.com/Yoyott29/Area/issues/16" rel="nofollow">#16</a>) : repris de JB, W4 en dépend</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W4</strong> : scan des dépendances qui bloque la PR en CI, SEC-DEPS (<a href="https://github.com/Yoyott29/Area/issues/38" rel="nofollow">#38</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W3</strong> : ADRs, ENG-ADR : les 3 passent en Accepted après la validation de l'archi (<a href="https://github.com/Yoyott29/Area/issues/37" rel="nofollow">#37</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>W12</strong> : passer les 3 ADRs de Proposed à Accepted, pour montrer ENG-ADR (<a href="https://github.com/Yoyott29/Area/issues/82" rel="nofollow">#82</a>)</li>
</ul>

<h2 id="arthur-v-mobile-m">Arthur V (mobile, M)</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>M2</strong> : squelette de l'app Flutter, écran « adresse du serveur » + écran de connexion (<a href="https://github.com/Yoyott29/Area/issues/25" rel="nofollow">#25</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>M5</strong> : APK buildé par Docker Compose, à prouver dès mercredi (<a href="https://github.com/Yoyott29/Area/issues/45" rel="nofollow">#45</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>M4</strong> : liste des automatisations (on/off) + exécutions (<a href="https://github.com/Yoyott29/Area/issues/44" rel="nofollow">#44</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>M8</strong> : version minimale du builder : créer le workflow MVP depuis le mobile (<a href="https://github.com/Yoyott29/Area/issues/59" rel="nofollow">#59</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>M6</strong> : script de démo du MVP (<a href="https://github.com/Yoyott29/Area/issues/46" rel="nofollow">#46</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <em>Bonus</em> <strong>M7</strong> : écran des services, connexion OAuth2 (<a href="https://github.com/Yoyott29/Area/issues/58" rel="nofollow">#58</a>)</li>
</ul>

<h2 id="tous">Tous</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>Clone propre :</strong> jeudi, un membre clone le repo, suit le README et lance <code>docker compose up --build</code></li>
<li class="task-list-item"><input type="checkbox" disabled> 🔴 <strong>Démo :</strong> jeudi soir, workflow MVP testé en entier depuis le web et depuis le mobile</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Soutenance :</strong> préparer la Defense 2, chacun explique sa contribution (<a href="https://github.com/Yoyott29/Area/issues/49" rel="nofollow">#49</a>)</li>
<li class="task-list-item"><input type="checkbox" disabled> <strong>Features additionnelles :</strong> décider la sélection finale à la réunion du 11/12 et mettre à jour <a href="/developer/additional-features">la page des features</a></li>
<li class="task-list-item"><input type="checkbox" disabled> Chaque PR ajoute ses tests</li>
</ul>

<h2 id="catalogue-progression-a-montrer">Catalogue : progression à montrer</h2>
<p>Il faut une progression <strong>démontrable</strong> sur au moins 4 des 11 points choisis.</p>
<table>
<thead><tr><th>Feature</th><th>Pts</th><th>Ce qu'on montre à la Defense 2</th><th>Tâche</th></tr></thead>
<tbody>
<tr><td>ENG-EXT</td><td>2</td><td>Discord et Gmail ajoutés sans modifier le moteur, <code>about.json</code> généré</td><td>S4, F6, F7, F10</td></tr>
<tr><td>SYS-HEALTH</td><td>1</td><td><code>/health</code> passe en erreur quand on coupe la base</td><td>F9</td></tr>
<tr><td>SEC-DEPS</td><td>1</td><td>une PR avec une dépendance vulnérable est bloquée par la CI</td><td>F1, W4</td></tr>
<tr><td>ENG-ADR</td><td>1</td><td>les 3 ADRs en Accepted, dont celui sur le moteur</td><td>W3, W12</td></tr>
</tbody>
</table>
<p><strong>Total : 5 points</strong> (marge de 1). SEC-CRYPTO (F11) est en bonus.</p>

<h2 id="points-dattention">Points d'attention</h2>
<ul>
<li>Le back est le goulot : S2 bloque S3, S5 et S7 ; F4 bloque F7, F10 et W5.</li>
<li>Si le back prend du retard mercredi, un des clients prend le connecteur Discord.</li>
<li>Le mobile doit tester le workflow, pas seulement l'afficher : M8 est obligatoire.</li>
<li>Si l'APK ne sort pas du Docker Compose mercredi, construire hors Docker et documenter le contournement.</li>
</ul>

<h2 id="bilan-rempli-a-la-reunion-du-1112">Bilan (rempli à la réunion du 11/12)</h2>
<ul>
<li>Fait :</li>
<li>Reporté au sprint 3 :</li>
<li>Rétro (à garder / à changer) :</li>
</ul>
</article>

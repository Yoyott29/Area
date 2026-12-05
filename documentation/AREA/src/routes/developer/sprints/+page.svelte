<svelte:head>
  <title>Sprints - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprints">Sprints</h1>
<p>On travaille en <strong>sprints d’une semaine</strong>, du lundi au vendredi, avec une <strong>réunion le vendredi</strong>.</p>
<p>Une page par sprint : Sprint 1, Sprint 2… Chacun coche ses tâches (<code>- [x]</code>) au fur et à mesure et pousse la mise à jour avec sa PR.</p>
<table>
<thead>
<tr>
<th>Sprint</th>
<th>Dates</th>
<th>Objectif</th>
</tr>
</thead>
<tbody>
<tr>
<td><a href="/developer/sprint-01">Sprint 1</a></td>
<td>30/11 → 04/12</td>
<td>Préparer la mid-term : démo Docker, archi validée, squelettes</td>
</tr>
<tr>
<td><a href="/developer/sprint-02">Sprint 2</a></td>
<td>07/12 → 11/12</td>
<td>Tout pour la Defense 2 (MVP) : tout se lance, workflow MVP testable sur le web et le mobile</td>
</tr>
</tbody>
</table>
<h2 id="les-codes-de-tâche">Les codes de tâche</h2>
<p>Ils viennent de la <a href="/developer/roadmap">roadmap</a> : une lettre pour le rôle, puis le numéro de la tâche dans ce rôle.</p>
<table>
<thead>
<tr>
<th>Lettre</th>
<th>Rôle</th>
<th>Qui</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>S</strong></td>
<td>Server (back)</td>
<td>Arthur P</td>
</tr>
<tr>
<td><strong>F</strong></td>
<td>Flexible (serveur, db, CI, Docker)</td>
<td>JB</td>
</tr>
<tr>
<td><strong>W</strong></td>
<td>Web</td>
<td>Eliott</td>
</tr>
<tr>
<td><strong>M</strong></td>
<td>Mobile</td>
<td>Arthur V</td>
</tr>
</tbody>
</table>
<h2 id="la-réunion-du-vendredi-30-min">La réunion du vendredi (30 min)</h2>
<ol>
<li><strong>Revue du sprint (10 min)</strong> : chacun montre ce qui est fini (démo si possible), on coche ce qui est fait.</li>
<li><strong>Rétro (10 min)</strong> : ce qui a marché, ce qui a bloqué, une chose à changer pour le prochain sprint.</li>
<li><strong>Planification (10 min)</strong> : on crée le fichier du sprint suivant, on reporte les tâches non finies, chacun choisit ses tâches dans la roadmap.</li>
</ol>
<h2 id="une-tâche-est-finie-quand">Une tâche est finie quand</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> le code est mergé sur <code>main</code> via une PR relue par 1 personne ;</li>
<li class="task-list-item"><input type="checkbox" disabled> la CI est verte ;</li>
<li class="task-list-item"><input type="checkbox" disabled> la doc est à jour si besoin (OpenAPI, pages Svelte) ;</li>
<li class="task-list-item"><input type="checkbox" disabled> pour une interface : testée au clavier / lecteur d’écran.</li>
</ul>
<h2 id="modèle-pour-un-nouveau-sprint">Modèle pour un nouveau sprint</h2>
<pre class="language-markdown">{@html `<code class="language-markdown"><span class="token title important"><span class="token punctuation">#</span> Sprint N : JJ/MM → JJ/MM</span>

<span class="token bold"><span class="token punctuation">**</span><span class="token content">Objectif :</span><span class="token punctuation">**</span></span> ...
<span class="token bold"><span class="token punctuation">**</span><span class="token content">Réunion :</span><span class="token punctuation">**</span></span> vendredi JJ/MM

<span class="token title important"><span class="token punctuation">##</span> Arthur P (back, S)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Sx</span><span class="token punctuation">**</span></span> : ...

<span class="token title important"><span class="token punctuation">##</span> JB (flexible, F)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Fx</span><span class="token punctuation">**</span></span> : ...

<span class="token title important"><span class="token punctuation">##</span> Eliott (web, W)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Wx</span><span class="token punctuation">**</span></span> : ...

<span class="token title important"><span class="token punctuation">##</span> Arthur V (mobile, M)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Mx</span><span class="token punctuation">**</span></span> : ...

<span class="token title important"><span class="token punctuation">##</span> Bilan (rempli à la réunion)</span>
<span class="token list punctuation">-</span> Fait :
<span class="token list punctuation">-</span> Reporté au sprint suivant :
<span class="token list punctuation">-</span> Rétro (à garder / à changer) :</code>`}</pre>
</article>

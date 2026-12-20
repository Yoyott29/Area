<svelte:head>
  <title>Sprints - AREA docs</title>
</svelte:head>

<article class="doc-content">
<h1 id="sprints">Sprints</h1>
<p>We work in <strong>one-week sprints</strong>, Monday to Friday, with a <strong>meeting on Friday</strong>. Sprint 3 is the exception: it covers the whole winter break, with online meetings on fixed dates.</p>
<p>One page per sprint: Sprint 1, Sprint 2… Everyone ticks their tasks (<code>- [x]</code>) as they go and pushes the update with their PR.</p>
<table>
<thead>
<tr>
<th>Sprint</th>
<th>Dates</th>
<th>Goal</th>
</tr>
</thead>
<tbody>
<tr>
<td><a href="/developer/sprint-01">Sprint 1</a></td>
<td>30/11 → 04/12</td>
<td>Get ready for the mid-term: Docker demo, validated architecture, skeletons</td>
</tr>
<tr>
<td><a href="/developer/sprint-02">Sprint 2</a></td>
<td>07/12 → 11/12</td>
<td>Everything the Defense 2 (MVP) needs: every part starts, the MVP workflow can be tested on web and mobile</td>
</tr>
<tr>
<td><a href="/developer/sprint-03">Sprint 3</a></td>
<td>17/12 → 03/01</td>
<td>Final product during the winter break: 10 services, web builds and monitors workflows, mobile monitors them, every requirement observable live</td>
</tr>
<tr>
<td><a href="/developer/sprint-03-review">Sprint 3 review</a></td>
<td>14/12 → 18/12</td>
<td>What the week after Defense 2 actually delivered, and what slipped</td>
</tr>
</tbody>
</table>
<h2 id="task-codes">Task codes</h2>
<p>They come from the <a href="/developer/roadmap">roadmap</a>: one letter for the role, then the task number within that role.</p>
<table>
<thead>
<tr>
<th>Letter</th>
<th>Role</th>
<th>Who</th>
</tr>
</thead>
<tbody>
<tr>
<td><strong>S</strong></td>
<td>Server (back end)</td>
<td>Arthur P</td>
</tr>
<tr>
<td><strong>F</strong></td>
<td>Flexible (server, database, CI, Docker)</td>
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
<h2 id="the-friday-meeting-30-min">The Friday meeting (30 min)</h2>
<ol>
<li><strong>Sprint review (10 min)</strong>: everyone shows what is finished (with a demo when possible), and we tick what is done.</li>
<li><strong>Retro (10 min)</strong>: what worked, what blocked us, one thing to change for the next sprint.</li>
<li><strong>Planning (10 min)</strong>: we create the next sprint page, carry over the unfinished tasks, and everyone picks their tasks from the roadmap.</li>
</ol>
<h2 id="a-task-is-done-when">A task is done when</h2>
<ul class="contains-task-list">
<li class="task-list-item"><input type="checkbox" disabled> the code is merged on <code>main</code> through a PR reviewed by 1 person;</li>
<li class="task-list-item"><input type="checkbox" disabled> the CI is green;</li>
<li class="task-list-item"><input type="checkbox" disabled> the docs are updated if needed (OpenAPI, Svelte pages);</li>
<li class="task-list-item"><input type="checkbox" disabled> for a user interface: tested with the keyboard and a screen reader.</li>
</ul>
<h2 id="template-for-a-new-sprint">Template for a new sprint</h2>
<pre class="language-markdown">{@html `<code class="language-markdown"><span class="token title important"><span class="token punctuation">#</span> Sprint N: DD/MM → DD/MM</span>

<span class="token bold"><span class="token punctuation">**</span><span class="token content">Goal:</span><span class="token punctuation">**</span></span> ...
<span class="token bold"><span class="token punctuation">**</span><span class="token content">Meeting:</span><span class="token punctuation">**</span></span> Friday DD/MM

<span class="token title important"><span class="token punctuation">##</span> Arthur P (back end, S)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Sx</span><span class="token punctuation">**</span></span>: ...

<span class="token title important"><span class="token punctuation">##</span> JB (flexible, F)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Fx</span><span class="token punctuation">**</span></span>: ...

<span class="token title important"><span class="token punctuation">##</span> Eliott (web, W)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Wx</span><span class="token punctuation">**</span></span>: ...

<span class="token title important"><span class="token punctuation">##</span> Arthur V (mobile, M)</span>
<span class="token list punctuation">-</span> [ ] <span class="token bold"><span class="token punctuation">**</span><span class="token content">Mx</span><span class="token punctuation">**</span></span>: ...

<span class="token title important"><span class="token punctuation">##</span> Review (filled in at the meeting)</span>
<span class="token list punctuation">-</span> Done:
<span class="token list punctuation">-</span> Carried over to the next sprint:
<span class="token list punctuation">-</span> Retro (keep / change):</code>`}</pre>
</article>

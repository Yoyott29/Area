// usage: node worker.mjs <pg|sqlite> <workerId> <nEvents>
const [kind, wid, n] = [process.argv[2], +process.argv[3], +process.argv[4]];
let inserted = 0, dup = 0, errors = 0;
const t0 = performance.now();
if (kind === 'pg') {
  const { default: pg } = await import('pg');
  const c = new pg.Client({ connectionString: 'postgres://postgres:bench@127.0.0.1:55432/postgres' });
  await c.connect();
  for (let i = 0; i < n; i++) {
    try {
      const r = await c.query('INSERT INTO seen_events(hook_id, external_id, payload) VALUES ($1,$2,$3) ON CONFLICT DO NOTHING', [1, 'evt-' + i, JSON.stringify({ w: wid, i })]);
      r.rowCount ? inserted++ : dup++;
    } catch (e) { errors++; }
  }
  await c.end();
} else {
  const { DatabaseSync } = await import('node:sqlite');
  const db = new DatabaseSync(process.argv[5]);
  db.exec('PRAGMA journal_mode=WAL; PRAGMA busy_timeout=' + (process.argv[6] ?? '0'));
  const st = db.prepare('INSERT INTO seen_events(hook_id, external_id, payload) VALUES (?,?,?) ON CONFLICT DO NOTHING');
  for (let i = 0; i < n; i++) {
    try { const r = st.run(1, 'evt-' + i, JSON.stringify({ w: wid, i })); r.changes ? inserted++ : dup++; }
    catch (e) { errors++; }
  }
}
console.log(JSON.stringify({ wid, inserted, dup, errors, ms: Math.round(performance.now() - t0) }));

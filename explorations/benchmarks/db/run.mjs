import { spawn } from 'node:child_process';
import { rmSync } from 'node:fs';
const W = 8, N = 5000;
const runAll = (args) => new Promise(res => { let done = 0; const out = []; const t0 = performance.now();
  for (let w = 0; w < W; w++) { const p = spawn('node', ['--no-warnings', 'worker.mjs', args[0], String(w), String(N), ...args.slice(1)]); let s=''; p.stdout.on('data', d => s += d);
    p.on('close', () => { out.push(JSON.parse(s)); if (++done === W) res({ wall: Math.round(performance.now() - t0), out }); }); } });
const sum = (o, k) => o.reduce((a, x) => a + x[k], 0);
// Postgres
const { default: pg } = await import('pg');
const c = new pg.Client({ connectionString: 'postgres://postgres:bench@127.0.0.1:55432/postgres' }); await c.connect();
await c.query('DROP TABLE IF EXISTS seen_events; CREATE TABLE seen_events(id bigserial primary key, hook_id int not null, external_id text not null, payload jsonb not null, seen_at timestamptz default now(), UNIQUE(hook_id, external_id))');
let r = await runAll(['pg']);
const rows = (await c.query('select count(*) from seen_events')).rows[0].count;
console.log(`postgres17: ${W} writers x ${N} inserts (same ${N} ids) wall=${r.wall}ms inserted=${sum(r.out,'inserted')} dup_skipped=${sum(r.out,'dup')} errors=${sum(r.out,'errors')} rows=${rows}`);
await c.end();
// SQLite
const { DatabaseSync } = await import('node:sqlite');
for (const bt of ['0', '5000']) {
  const f = `./ev-${bt}.db`; for (const s of ['', '-wal', '-shm']) rmSync(f + s, { force: true });
  const db = new DatabaseSync(f); db.exec('PRAGMA journal_mode=WAL; CREATE TABLE seen_events(id integer primary key, hook_id int not null, external_id text not null, payload text not null, seen_at text default CURRENT_TIMESTAMP, UNIQUE(hook_id, external_id))'); db.close();
  r = await runAll(['sqlite', f, bt]);
  const d2 = new DatabaseSync(f); const cnt = d2.prepare('select count(*) c from seen_events').get().c;
  console.log(`sqlite(WAL, busy_timeout=${bt}ms): ${W} writers x ${N} wall=${r.wall}ms inserted=${sum(r.out,'inserted')} dup_skipped=${sum(r.out,'dup')} errors(SQLITE_BUSY)=${sum(r.out,'errors')} rows=${cnt}`);
}

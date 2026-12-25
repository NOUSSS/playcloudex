// node mesure.mjs <java> <modèle de serveur> <ancien jar> <nouveau jar> <empreinte de Linux> <a|b> : le serveur PvP sous Windows, comme l'appli le lance
import { spawn } from 'node:child_process'; import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import crypto from 'node:crypto'; import net from 'node:net';
const [java, modele, ancien, neuf, args0, partie] = process.argv.slice(2), ici = import.meta.dirname, T = path.resolve(modele, '..');
const ARGS = fs.readFileSync(args0, 'utf8').trim().split(/\s+/); let port = 25700;
const att = ms => new Promise(r => setTimeout(r, ms)), dire = (...a) => console.log(...a);
const sha = s => crypto.createHash('sha256').update(s).digest('hex').slice(0, 12), med = l => [...l].sort((a, b) => a - b)[l.length >> 1];
async function lancer(nom, jar, opts = {}) {
  const d = path.join(T, 's-' + nom); fs.rmSync(d, { recursive: true, force: true }); fs.cpSync(modele, d, { recursive: true }); fs.rmSync(path.join(d, 'world'), { recursive: true, force: true }); fs.rmSync(path.join(d, 'world_the_end'), { recursive: true, force: true });
  fs.copyFileSync(jar, path.join(d, 'plugins', 'PVP.jar')); if (opts.outils) for (const f of ['Empreinte.jar', 'Essai79.jar']) fs.copyFileSync(path.join(ici, f), path.join(d, 'plugins', f));
  const p0 = ++port, sp = path.join(d, 'server.properties'); fs.writeFileSync(sp, fs.readFileSync(sp, 'latin1').replace(/^server-port=.*$/m, 'server-port=' + p0).replace(/^server-ip=.*$/m, 'server-ip=127.0.0.1'), 'latin1');
  const t0 = performance.now(), p = spawn(java, [...ARGS, ...(opts.java || []), '-Dterminal.jline=false', '-Dterminal.ansi=false', '-jar', 'server.jar', '--nogui'], { cwd: d, stdio: ['pipe', 'pipe', 'pipe'] });
  try { os.setPriority(p.pid, os.constants.priority.PRIORITY_ABOVE_NORMAL); } catch (e) { dire('priorité', e.message); }
  const s = { p, d, port: p0, log: '', t: {} }; const lire = x => { s.log += x; const m = performance.now() - t0; if (!s.t.done && s.log.includes('Done (')) s.t.done = m; if (!s.t.prets && s.log.includes('terrains construits')) s.t.prets = m; };
  p.stdout.on('data', lire); p.stderr.on('data', lire); s.fin = new Promise(r => p.on('exit', c => { s.mort = true; r(c); }));
  s.vu = async (re, ms = 240000) => { const f = Date.now() + ms; while (!re.test(s.log)) { if (Date.now() > f || s.mort) { dire('PAS VU', String(re), s.mort ? 'serveur mort' : '', s.log.slice(-1500)); return false; } await att(20); } return true; };
  s.dit = c => p.stdin.write(c + '\n'); s.stop = async () => { s.dit('stop'); await Promise.race([s.fin, att(30000)]); if (!s.mort) p.kill(); fs.rmSync(d, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 }); };
  return s;
}
const s1 = x => (x / 1000).toFixed(2), soucis = l => l.split(/\r?\n/).filter(x => /ERROR|SEVERE|Exception|repris|bloqu|pas construit|Biomes|arr.te pas|dans le fil/.test(x) && !/Ambiguous plugin/.test(x)).map(x => x.slice(0, 170));
async function temps(titre, n, java) {
  const r = { ancien: [], pr79: [], neuf: [] };
  for (let i = 0; i < n; i++) for (const [k, j] of [['ancien', ancien], ['pr79', path.join(ici, 'pr79.jar')], ['neuf', neuf]]) { const s = await lancer('t', j, { java }); await s.vu(/Done \(/); await s.vu(/terrains construits/); r[k].push([s.t.done, s.t.prets]); await s.stop(); }
  for (const k in r) dire(titre, k, 'ouverture', s1(med(r[k].map(x => x[0]))), '[' + r[k].map(x => s1(x[0])).join(' ') + ']', 'tout bâti', s1(med(r[k].map(x => x[1]))), '[' + r[k].map(x => s1(x[1])).join(' ') + ']');
}
async function empreinte(nom, jar, java = []) {
  const s = await lancer('e', jar, { outils: true, java }); await s.vu(/Done \(/); await s.vu(/terrains construits/); await att(5000);
  const f = n => path.join(T, nom + '.' + n); s.dit('empreinte ' + f('monde')); await s.vu(/EMPREINTE faite/); s.dit('lumieres ' + f('lum') + ' 1500'); await s.vu(/LUMIERES faites/); s.dit('abimer'); await s.vu(/ABIMER fait/); await att(1500); s.log = s.log.replace('EMPREINTE faite', ''); s.dit('empreinte ' + f('apres')); await s.vu(/EMPREINTE faite/);
  const l = x => fs.readFileSync(f(x), 'utf8').replace(/\r/g, '');
  // Les noms affichés dépendent de l'encodage de la console de Java : seuls les blocs, la lumière et les entités comptent.
  const monde = l('monde').split('\n').filter(x => !x.includes(' entite ')).join('\n'), ent = l('monde').split('\n').filter(x => x.includes(' entite ')).map(x => x.split(' ').slice(0, 6).join(' ')).sort().join('\n');
  dire('empreinte', nom.padEnd(10), 'monde', sha(monde), 'entités', sha(ent), 'lumières', sha(l('lum')), 'abîmé puis remis', sha(l('apres').split('\n').filter(x => !x.includes(' entite ')).map(x => x.replace(/ ciel.*/, '')).join('\n')), s.log.match(/PANNE.*/)?.[0] || '');
  const q = soucis(s.log), c = {}; for (const x of q) { const k = x.replace(/^\[.*?\]: /, '').replace(/^\[PVP\] .* : c/, 'c'); c[k] = (c[k] || 0) + 1; } for (const k in c) dire('   ', c[k], '×', k); await s.stop();
}
const ouvert = p => new Promise(r => { const c = net.connect(p, '127.0.0.1'); c.on('connect', () => { c.destroy(); r(true); }); c.on('error', () => r(false)); });
async function robots() { for (const [nom, jar] of [['neuf', neuf]]) { const s = await lancer('r', jar); await s.vu(/Done \(/); const t0 = Date.now(); while (!await ouvert(s.port)) await att(20); dire('--- robots', nom, 'port ouvert', s1(s.t.done));
  const b = spawn(process.execPath, [path.join(ici, 'entree.mjs'), s.port, 10, 45], { stdio: 'inherit', env: { ...process.env, T0: t0 } }); await new Promise(r => b.on('exit', r)); soucis(s.log).forEach(x => dire('   ', x)); await s.stop(); } }
dire('machine', os.cpus().length, 'cœurs', os.cpus()[0].model, os.release());
if (partie === 'a') { await temps('seul', 4); const occ = Array.from({ length: os.cpus().length }, () => spawn(process.execPath, ['-e', 'for(;;);'])); await temps('processeur pris par autre chose', 2); occ.forEach(o => o.kill()); }
if (partie === 'b') { await empreinte('publie', ancien); await empreinte('neuf', neuf); await empreinte('sale', neuf, ['-Dpanne=sale:3']); await empreinte('refus', neuf, ['-Dpanne=refus:1']); await empreinte('ordre', neuf, ['-Dpanne=melange:7']); }
if (partie === 'c') { await robots(); await empreinte('boucle', neuf, ['-Dpanne=boucle:40']); }
process.exit(0);

// entree.mjs <port> <robots> <secondes> : robots qui entrent d'un coup et lancent aussitôt ; dit ce qu'ils lisent et où on les met, avec un sol dessous ou non
import { createRequire } from 'module'; const require = createRequire(process.env.BOTS + '/'); const mineflayer = require('mineflayer'); const { Vec3 } = require('vec3');
const [port, n, sec] = process.argv.slice(2); const t0 = +process.env.T0 || Date.now(); const B = []; const s = () => ((Date.now() - t0) / 1000).toFixed(2).padStart(6);
const R = { 0: ['/file nodebuff'], 1: ['/file nodebuff'], 2: ['/file tous'], 3: ['/file tous'], 4: ['/ffa sumo'], 5: ['/duel Robot6 hikabrain'], 6: ['~600', '/accepter Robot5'], 7: ['/file sumo', '~3000', '/file fragile', '/pret'], 8: ['/file fragile', '/pret'], 9: ['/file fragile', '/pret'] };
for (let i = 0; i < +n; i++) {
  const b = mineflayer.createBot({ host: '127.0.0.1', port: +port, username: 'Robot' + i, version: '1.8.8', auth: 'offline', viewDistance: 'tiny', checkTimeoutInterval: 120000 }); B[i] = b;
  const dit = (...x) => console.log(s(), 'R' + i, ...x);
  b.on('kicked', r => dit('EXPULSÉ', JSON.stringify(r).slice(0, 200))); b.on('error', e => dit('ERREUR', e.message)); b.on('death', () => dit('MORT'));
  b.on('message', m => { const t = m.toString(); if (/constru|prises|libre|Combat|combat|attente|cherche plus|Endroit|endroit|VS|contre|arrêt/i.test(t) && !/\+ Robot/.test(t)) dit('lit', t.slice(0, 130)); });
  let lieu = ''; b.on('forcedMove', () => { const p = b.entity.position; const l = p.x < -300 ? 'salle' : p.x > 300 ? 'arene' : 'lobby'; const k = l + ' ' + Math.round(p.z / 320); if (k === lieu) return; lieu = k;
    setTimeout(() => { const q = b.entity.position; let sol = null; for (let d = 0; d < 12 && !sol; d++) { const c = b.blockAt(new Vec3(q.x, q.y - d, q.z)); if (c && c.boundingBox === 'block') sol = c.name + ' à ' + d; } dit('MIS', k, `(${p.x.toFixed(0)} ${p.y.toFixed(0)} ${p.z.toFixed(0)})`, 'sol:', sol || 'RIEN (y=' + q.y.toFixed(1) + ')'); }, 1500); });
  b.once('spawn', async () => { dit('entré'); for (const c of R[i % 10] || []) { if (c[0] === '~') { await new Promise(r => setTimeout(r, +c.slice(1))); continue; } b.chat(c); await new Promise(r => setTimeout(r, 150)); } });
}
setTimeout(() => { for (const b of B) b.quit(); setTimeout(() => process.exit(), 500); }, sec * 1000);

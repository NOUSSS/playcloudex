// Ce que parcours.mjs --avant donne à regarder : chaque écran changé, avant et après côte à côte, la planche de son parcours
// entier, et les textes remplacés à un endroit mais encore affichés ailleurs.
import { mkdirSync, readFileSync, rmSync } from "node:fs";
import { join } from "node:path";

const HAUT = 'font:18px/1.4 "Liberation Sans",Arial,sans-serif;color:#1b1917;background:#f4f1ea';
const net = (t) => t.replace(/&/g, "&amp;").replace(/</g, "&lt;");
const lignes = (t) => new Set((t || "").split("\n").map((l) => l.trim()).filter((l) => l.length > 7 && /[a-zà-ÿ]{3}.*\s/i.test(l)));

export async function comparer(chromium, sortie, noms, rendus) {
  for (const d of ["changes", "planches"]) { rmSync(join(sortie, d), { recursive: true, force: true }); mkdirSync(join(sortie, d), { recursive: true }); }
  const nav = await chromium.launch(), p = await nav.newPage({ viewport: { width: 1600, height: 900 } });
  const image = (nom, cote, i) => "data:image/png;base64," + readFileSync(join(sortie, "ecrans", nom, cote, String(i + 1).padStart(2, "0") + ".png")).toString("base64");
  // Le rectangle qui a changé, ou null. Quelques points à peine différents : le rendu d'une lettre, pas un changement.
  const zone = (a, b) => p.evaluate(async ([a, b]) => {
    const lire = async (u) => { const i = new Image(); i.src = u; await i.decode(); return i; }, [x, y] = [await lire(a), await lire(b)], l = Math.max(x.width, y.width), h = Math.max(x.height, y.height);
    const points = (i) => { const c = new OffscreenCanvas(l, h).getContext("2d"); c.drawImage(i, 0, 0); return c.getImageData(0, 0, l, h).data; }, m = points(x), n = points(y);
    let g = l, t = h, d = -1, f = -1, nombre = 0;
    for (let i = 0; i < m.length; i += 4) if (Math.abs(m[i] - n[i]) + Math.abs(m[i + 1] - n[i + 1]) + Math.abs(m[i + 2] - n[i + 2]) + Math.abs(m[i + 3] - n[i + 3]) > 48) { const c = (i / 4) % l, r = Math.floor(i / 4 / l); nombre++; g = Math.min(g, c); d = Math.max(d, c); t = Math.min(t, r); f = Math.max(f, r); }
    return nombre > 12 ? { x: g, y: t, l: d - g + 1, h: f - t + 1, sur: y.width } : null;
  }, [a, b]);
  const photo = async (fichier, html, largeur) => { await p.setViewportSize({ width: largeur, height: 600 }); await p.setContent(html); await p.screenshot({ path: fichier, fullPage: true }); };

  const changes = [], partis = new Map(), venus = new Set(), tous = [];
  for (const nom of noms) {
    const { avant, apres } = rendus[nom], vus = [];
    for (const [i, titre] of apres.ecrans.entries()) {
      const j = avant.ecrans.indexOf(titre), b = image(nom, "apres", i), a = j < 0 ? null : image(nom, "avant", j), z = a && await zone(a, b);
      const x = { nom, titre, b, a, z, etat: a ? (z ? "change" : "") : avant.erreurs.length ? "" : "nouveau" };
      vus.push(x); tous.push([nom, titre, lignes(apres.mots[i])]);
      if (!x.etat) continue;
      changes.push(x);
      if (a) { const la = lignes(avant.mots[j]), ici = lignes(apres.mots[i]); for (const l of la) if (!ici.has(l)) partis.set(l, titre); for (const l of ici) if (!la.has(l)) venus.add(l); }
      const f = String(changes.length).padStart(2, "0") + ".png", large = z ? z.sur : 800; x.fichier = "changes/" + f;
      const cadre = z ? `<i style="position:absolute;outline:3px solid #e5531a;outline-offset:4px;left:${100 * z.x / large}%;top:0;width:${100 * z.l / large}%;height:0" data-y="${z.y}" data-h="${z.h}"></i>` : "";
      const bloc = (t, u, plus) => `<figure style="margin:0;flex:1;min-width:0"><figcaption style="margin-bottom:8px">${t}</figcaption><div style="position:relative"><img src="${u}" style="width:100%;display:block">${plus}</div></figure>`;
      await photo(join(sortie, x.fichier), `<body style="margin:0;padding:24px;${HAUT}"><b>${net(nom)} : ${net(titre)}</b><main style="display:flex;gap:24px;margin-top:16px;align-items:flex-start">${a ? bloc("Avant", a, "") : ""}${bloc(a ? "Après" : "Nouvel écran", b, cadre)}</main>
        <script>onload=()=>document.querySelectorAll("i").forEach(i=>{const m=i.previousSibling,k=m.clientHeight/m.naturalHeight;i.style.top=i.dataset.y*k+"px";i.style.height=i.dataset.h*k+"px"})</script>`, (a ? 2 : 1) * Math.min(large, 1000) + 72);
    }
    if (!vus.some((x) => x.etat)) continue;
    const l = Math.max(...await p.evaluate((u) => Promise.all(u.map(async (s) => { const i = new Image(); i.src = s; await i.decode(); return i.width; })), vus.map((x) => x.b))) > 500 ? 480 : 240;
    await photo(join(sortie, "planches", nom + ".png"), `<body style="margin:0;padding:24px;${HAUT}"><b>${net(nom)}</b><main style="display:flex;flex-wrap:wrap;gap:20px;margin-top:16px;align-items:flex-start">${vus.map((x, i) =>
      `<figure style="margin:0;width:${l}px"><figcaption style="font-size:15px;margin-bottom:6px${x.etat ? ";color:#c23f0c" : ""}">${i + 1}. ${net(x.titre)}${x.etat ? " (" + (x.a ? "changé" : "nouveau") + ")" : ""}</figcaption><div style="max-height:${l * 2.2}px;overflow:hidden;${x.etat ? "outline:3px solid #e5531a" : ""}"><img src="${x.b}" style="width:100%;display:block"></div></figure>`).join("")}</main>`, 4 * l + 108);
  }
  await nav.close();

  const disparus = noms.flatMap((nom) => rendus[nom].avant.ecrans.filter((t) => !rendus[nom].apres.ecrans.includes(t)).map((t) => nom + " : " + t));
  console.log("\nÀ REGARDER (" + sortie + ")");
  if (!changes.length) console.log("  Aucun écran de ces parcours ne change. Si la branche devait en changer un, il manque un parcours, ou le changement ne se voit pas.");
  for (const nom of noms) if (rendus[nom].avant.erreurs.length) console.log("  « " + nom + " » n'allait pas au bout avant ; à comparer à la main ensuite : " + rendus[nom].avant.erreurs[0].split("\n")[0]);
  for (const x of changes) console.log("  " + x.fichier + "  " + x.nom + " : " + x.titre + (x.a ? "" : " (nouveau)"));
  for (const t of disparus) console.log("  écran disparu : " + t);
  if (changes.length) console.log("  planches/ : ces parcours en entier, l'écran changé entouré");
  const restes = [...partis].filter(([l]) => !venus.has(l)).map(([l, ou]) => [l, ou, tous.filter(([, , t]) => t.has(l)).map(([n, t]) => n + " : " + t)]).filter(([, , la]) => la.length);
  if (restes.length) console.log("\nTexte retiré d'un écran, mais encore affiché ailleurs : oublié là-bas ?");
  for (const [l, ou, la] of restes.slice(0, 20)) console.log("  « " + l.slice(0, 120) + " » (retiré de : " + ou + ")\n      " + la.slice(0, 5).join("\n      "));
}

// Image des liens partagés d'un serveur (og:image, 1200 × 630), faite à la demande par le Worker
// « cloudex-site » : nom du serveur sur son étiquette Dymo, qui héberge, joueurs en ligne et leurs
// têtes, adresse. Sans bibliothèque : l'image est dessinée dans un tableau de couleurs indexées puis
// écrite en PNG (compression du moteur, CompressionStream). Le texte prend la police du jeu
// (font/ascii.png de Minecraft, lue chez assets.mcasset.cloud) ; les accents français y sont
// ajoutés à la main, la police ASCII n'en a pas. Têtes des joueurs : mc-heads.net (8 × 8).

const L = 1200, H = 630;
const MCASSET = "https://assets.mcasset.cloud/26.2/assets/minecraft/textures/font/ascii.png";

// ---------------------------------------------------------------- PNG : lecture et écriture

const TABLE_CRC = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; }
  return t;
})();
function crc32(octets) {
  let c = 0xffffffff;
  for (let i = 0; i < octets.length; i++) c = TABLE_CRC[(c ^ octets[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
async function passer(octets, flux) {
  return new Uint8Array(await new Response(new Blob([octets]).stream().pipeThrough(flux)).arrayBuffer());
}

// PNG non entrelacé (profondeur 1 ou 8, gris, RVB, palette ou RVBA) → { l, h, px: RVBA }.
async function lirePng(octets) {
  const vue = new DataView(octets.buffer, octets.byteOffset, octets.byteLength);
  let i = 8, l = 0, h = 0, prof = 8, type = 6, palette = null, transp = null;
  const donnees = [];
  while (i < octets.length) {
    const n = vue.getUint32(i), sorte = String.fromCharCode(...octets.subarray(i + 4, i + 8)), c = octets.subarray(i + 8, i + 8 + n);
    if (sorte === "IHDR") { l = vue.getUint32(i + 8); h = vue.getUint32(i + 12); prof = c[8]; type = c[9]; if (c[12]) throw new Error("entrelacé"); }
    else if (sorte === "PLTE") palette = c;
    else if (sorte === "tRNS") transp = c;
    else if (sorte === "IDAT") donnees.push(c);
    i += 12 + n;
  }
  const brut = await passer(new Uint8Array(await new Blob(donnees).arrayBuffer()), new DecompressionStream("deflate"));
  const canaux = { 0: 1, 2: 3, 3: 1, 4: 2, 6: 4 }[type];
  const parLigne = Math.ceil(l * canaux * prof / 8), bpp = Math.max(1, canaux * prof / 8);
  const lignes = new Uint8Array(parLigne * h);
  for (let y = 0; y < h; y++) {
    const f = brut[y * (parLigne + 1)], src = brut.subarray(y * (parLigne + 1) + 1, (y + 1) * (parLigne + 1));
    const ici = y * parLigne, avant = ici - parLigne;
    for (let x = 0; x < parLigne; x++) {
      const a = x >= bpp ? lignes[ici + x - bpp] : 0, b = y ? lignes[avant + x] : 0, cc = y && x >= bpp ? lignes[avant + x - bpp] : 0;
      let v = src[x];
      if (f === 1) v += a; else if (f === 2) v += b; else if (f === 3) v += (a + b) >> 1;
      else if (f === 4) { const p = a + b - cc, pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - cc); v += pa <= pb && pa <= pc ? a : pb <= pc ? b : cc; }
      lignes[ici + x] = v;
    }
  }
  const px = new Uint8Array(l * h * 4);
  for (let y = 0; y < h; y++) for (let x = 0; x < l; x++) {
    const o = (y * l + x) * 4, ici = y * parLigne;
    if (type === 3) {
      const k = prof === 8 ? lignes[ici + x] : (lignes[ici + (x >> 3)] >> (7 - (x & 7))) & 1;
      px[o] = palette[k * 3]; px[o + 1] = palette[k * 3 + 1]; px[o + 2] = palette[k * 3 + 2];
      px[o + 3] = transp && k < transp.length ? transp[k] : 255;
    } else if (type === 0) { const v = lignes[ici + x]; px[o] = px[o + 1] = px[o + 2] = v; px[o + 3] = 255; }
    else if (type === 4) { const v = lignes[ici + x * 2]; px[o] = px[o + 1] = px[o + 2] = v; px[o + 3] = lignes[ici + x * 2 + 1]; }
    else { for (let k = 0; k < canaux; k++) px[o + k] = lignes[ici + x * canaux + k]; if (canaux === 3) px[o + 3] = 255; }
  }
  return { l, h, px };
}

function morceau(sorte, contenu) {
  const tout = new Uint8Array(12 + contenu.length), vue = new DataView(tout.buffer);
  vue.setUint32(0, contenu.length);
  for (let k = 0; k < 4; k++) tout[4 + k] = sorte.charCodeAt(k);
  tout.set(contenu, 8);
  vue.setUint32(8 + contenu.length, crc32(tout.subarray(4, 8 + contenu.length)));
  return tout;
}
async function ecrirePng(indices, couleurs) {
  const ihdr = new Uint8Array(13), v = new DataView(ihdr.buffer);
  v.setUint32(0, L); v.setUint32(4, H); ihdr[8] = 8; ihdr[9] = 3;
  const plte = new Uint8Array(couleurs.length * 3);
  couleurs.forEach((c, k) => { plte[k * 3] = c >> 16; plte[k * 3 + 1] = (c >> 8) & 255; plte[k * 3 + 2] = c & 255; });
  const brut = new Uint8Array((L + 1) * H);
  for (let y = 0; y < H; y++) brut.set(indices.subarray(y * L, (y + 1) * L), y * (L + 1) + 1);
  const idat = await passer(brut, new CompressionStream("deflate"));
  return new Blob([new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]), morceau("IHDR", ihdr), morceau("PLTE", plte), morceau("IDAT", idat), morceau("IEND", new Uint8Array(0))]);
}

// ---------------------------------------------------------------- dessin

class Toile {
  constructor() { this.px = new Uint8Array(L * H); this.couleurs = []; this.index = new Map(); }
  couleur(c) {
    if (this.index.has(c)) return this.index.get(c);
    if (this.couleurs.length < 256) { this.index.set(c, this.couleurs.length); this.couleurs.push(c); return this.couleurs.length - 1; }
    let mieux = 0, ecart = Infinity;   // palette pleine : la couleur la plus proche
    this.couleurs.forEach((d, k) => { const e = Math.abs((c >> 16) - (d >> 16)) + Math.abs(((c >> 8) & 255) - ((d >> 8) & 255)) + Math.abs((c & 255) - (d & 255)); if (e < ecart) { ecart = e; mieux = k; } });
    return mieux;
  }
  rect(x, y, l, h, c) {
    const k = this.couleur(c);
    for (let j = Math.max(0, y); j < Math.min(H, y + h); j++) this.px.fill(k, j * L + Math.max(0, x), j * L + Math.min(L, x + l));
  }
}

// Police du jeu : un glyphe par case de 8 × 8, largeur lue dans l'image, une colonne d'espace.
class Police {
  constructor(img) {
    this.img = img; this.largeurs = new Array(256).fill(0);
    for (let code = 0; code < 256; code++) {
      let fin = -1;
      for (let x = 0; x < 8; x++) for (let y = 0; y < 8; y++) if (this.plein(code, x, y)) fin = Math.max(fin, x);
      this.largeurs[code] = fin + 1;
    }
    this.largeurs[32] = 3;
  }
  plein(code, x, y) { const gx = (code % 16) * 8 + x, gy = Math.floor(code / 16) * 8 + y; return this.img.px[(gy * this.img.l + gx) * 4 + 3] > 0; }
  // Lettre accentuée → lettre de base et marque dessinée au-dessus (ou cédille dessous).
  decomposer(ch) {
    const b = ch.normalize("NFD"), base = b[0], marque = b.slice(1);
    const sorte = /́/.test(marque) ? "aigu" : /̀/.test(marque) ? "grave" : /̂/.test(marque) ? "circ" : /̈/.test(marque) ? "trema" : /̧/.test(marque) ? "cedille" : null;
    const code = base.charCodeAt(0);
    return { code: code < 128 ? code : 63, sorte, majuscule: base >= "A" && base <= "Z" };
  }
  largeur(texte, e) {
    let n = 0;
    for (const ch of texte) n += (this.largeurs[this.decomposer(ch).code] + 1) * e;
    return Math.max(0, n - e);
  }
  ecrire(toile, texte, x, y, e, c, ombre) {
    if (ombre != null) this.ecrire(toile, texte, x + e, y + e, e, ombre);
    const k = toile.couleur(c);
    const point = (px, py) => { for (let j = 0; j < e; j++) { const yy = y + py * e + j; if (yy < 0 || yy >= H) continue; const d = yy * L + x + px * e; for (let i = 0; i < e; i++) if (x + px * e + i >= 0 && x + px * e + i < L) toile.px[d + i] = k; } };
    for (const ch of texte) {
      const { code, sorte, majuscule } = this.decomposer(ch), l = this.largeurs[code];
      let sansPoint = (sorte === "circ" || sorte === "trema") && code === 105;   // î, ï : sans le point du i
      for (let gy = 0; gy < 8; gy++) for (let gx = 0; gx < 8; gx++) if (this.plein(code, gx, gy) && !(sansPoint && gy < 2)) point(gx, gy);
      const m = Math.floor((l - 1) / 2), haut = majuscule ? -2 : 0;
      const marques = { aigu: [[m + 1, haut], [m, haut + 1]], grave: [[m - 1, haut], [m, haut + 1]],
        circ: [[m - 1, haut + 1], [m, haut], [m + 1, haut + 1]], trema: [[m - 1, haut], [m + 1, haut]], cedille: [[m, 8], [m - 1, 9]] }[sorte] || [];
      for (const [mx, my] of marques) point(mx, my);
      x += (l + 1) * e;
    }
  }
}

let policeEnCache = null;
async function police() {
  if (!policeEnCache) {
    const r = await fetch(MCASSET, { cf: { cacheTtl: 2592000, cacheEverything: true } });
    if (!r.ok) throw new Error("police " + r.status);
    policeEnCache = new Police(await lirePng(new Uint8Array(await r.arrayBuffer())));
  }
  return policeEnCache;
}

// Tête d'un joueur (8 × 8) : par son pseudo, le skin par défaut pour un joueur Bedrock (pseudo en « . »).
async function tete(pseudo) {
  const qui = !pseudo || pseudo.startsWith(".") || !/^[A-Za-z0-9_]{3,16}$/.test(pseudo) ? "MHF_Steve" : pseudo;
  try {
    const r = await fetch("https://mc-heads.net/avatar/" + encodeURIComponent(qui) + "/8", { cf: { cacheTtl: 86400, cacheEverything: true } });
    if (!r.ok) throw new Error();
    const img = await lirePng(new Uint8Array(await r.arrayBuffer()));
    return img.l === 8 && img.h === 8 ? img : null;
  } catch (e) {
    return qui === "MHF_Steve" ? null : tete("");
  }
}
function poserTete(toile, img, x, y, taille) {
  const e = taille / 8;
  for (let j = 0; j < 8; j++) for (let i = 0; i < 8; i++) {
    const o = (j * 8 + i) * 4;
    if (img.px[o + 3] < 128) continue;
    toile.rect(x + i * e, y + j * e, e, e, (img.px[o] << 16) | (img.px[o + 1] << 8) | img.px[o + 2]);
  }
}

// ---------------------------------------------------------------- la vignette

const MUR = 0x2b2926, ENCRE = 0x141210, TEXTE = 0xf4f1ea, GRIS = 0xa39b8f, DISCRET = 0x7d766c, VERT = 0x6fd08c;
const hex = (c) => parseInt(c.slice(1), 16);
const pluriel = (n, mot) => n + " " + mot + (n > 1 ? "s" : "");

// Ce que montre la vignette, d'après la vue publique du serveur (/public/serveur).
export function etatVignette(s) {
  const h = s.hebergeur, sotf = s.jeu === "sotf";
  const enJeu = h && h.etat === "enligne" ? (h.joueurs || []) : [];
  return { nom: s.nom || s.id, sotf, hote: h ? h.pseudo : null, enLigne: !!(h && h.etat === "enligne"), joueurs: sotf ? [] : enJeu.slice(0, 40),
    adresse: (s.adresses && s.adresses.java) || null, dernier: s.parQui || null };
}

export async function dessinerVignette(etat, cle) {
  const p = await police(), t = new Toile(), c = hex(cle);
  t.rect(0, 0, L, H, MUR);
  t.rect(0, 0, 20, H, c);   // le porte-clés du serveur, sur le bord

  p.ecrire(t, "Cloudex", 72, 56, 4, GRIS);

  // Nom sur l'étiquette Dymo.
  const nom = etat.nom.length > 40 ? etat.nom.slice(0, 37) + "..." : etat.nom;
  const e = Math.max(4, Math.min(10, Math.floor((L - 72 - 72 - 64) / Math.max(1, p.largeur(nom, 1)))));
  const lNom = p.largeur(nom, e);
  t.rect(72, 112, lNom + 64, 8 * e + 48, ENCRE);
  p.ecrire(t, nom, 104, 112 + 24, e, TEXTE);

  let y = 112 + 8 * e + 48 + 64;
  if (etat.hote) {
    let x = 72;
    if (!etat.sotf) { const img = await tete(etat.hote); if (img) { poserTete(t, img, 72, y, 112); x = 72 + 112 + 36; } }
    const pseudo = etat.hote.replace(/^\./, "");
    p.ecrire(t, pseudo + (etat.enLigne ? (etat.sotf ? " héberge la partie" : " héberge") : " a la clé"), x, y + 8, 6, c, ENCRE);
    const ligne2 = etat.sotf ? (etat.enLigne ? "Partie lancée" : "La partie démarre")
      : etat.enLigne ? (etat.joueurs.length ? pluriel(etat.joueurs.length, "joueur") + " en ligne" : "Personne en jeu pour l'instant") : "Le serveur démarre";
    p.ecrire(t, ligne2, x, y + 72, 5, etat.enLigne && etat.joueurs.length ? VERT : TEXTE, ENCRE);
    y += 112 + 40;
    const tetes = etat.joueurs.slice(0, 14);
    const imgs = await Promise.all(tetes.map(tete));
    let xx = 72;
    imgs.forEach((img) => { if (img) { poserTete(t, img, xx, y, 56); xx += 56 + 14; } });
    if (etat.joueurs.length > tetes.length) p.ecrire(t, "+" + (etat.joueurs.length - tetes.length), xx + 6, y + 14, 4, GRIS);
  } else {
    p.ecrire(t, "Libre", 72, y, 8, TEXTE, ENCRE);
    p.ecrire(t, "Personne n'héberge en ce moment", 72, y + 92, 4, GRIS);
    if (etat.dernier) {
      const img = etat.sotf ? null : await tete(etat.dernier);
      if (img) poserTete(t, img, 72, y + 148, 40);
      p.ecrire(t, "Dernier hôte : " + etat.dernier.replace(/^\./, ""), img ? 72 + 40 + 16 : 72, y + 152, 4, GRIS);
    }
  }

  if (etat.adresse) p.ecrire(t, etat.adresse, 72, H - 56, 4, DISCRET);
  return ecrirePng(t.px, t.couleurs);
}

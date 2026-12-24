// Le pack des potes d'un serveur Fabric ou NeoForge : un .mrpack, zip d'un seul fichier qui dit quels mods
// prendre chez Modrinth, avec leurs empreintes. Aucun jar ne passe par ici.
// Format : https://support.modrinth.com/en/articles/8802351-modrinth-modpack-format-mrpack

const TABLE = Uint32Array.from({ length: 256 }, (_, n) => { for (let i = 0; i < 8; i++) n = n & 1 ? (n >>> 1) ^ 0xedb88320 : n >>> 1; return n >>> 0; });
function crc32(octets) {
  let c = 0xffffffff;
  for (const o of octets) c = TABLE[(c ^ o) & 255] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

// Un zip d'un fichier, sans compression.
function zip(nom, contenu) {
  const n = new TextEncoder().encode(nom), t = n.length, c = contenu.length;
  const sortie = new Uint8Array(30 + t + c + 46 + t + 22), v = new DataView(sortie.buffer), crc = crc32(contenu);
  // Commun aux deux en-têtes : version 2.0, noms en UTF-8, 1er janvier 1980.
  const commun = (i) => { v.setUint16(i, 20, true); v.setUint16(i + 2, 0x800, true); v.setUint16(i + 8, 0x21, true); v.setUint32(i + 10, crc, true); v.setUint32(i + 14, c, true); v.setUint32(i + 18, c, true); v.setUint16(i + 22, t, true); };
  v.setUint32(0, 0x04034b50, true); commun(4);
  sortie.set(n, 30); sortie.set(contenu, 30 + t);
  const d = 30 + t + c, f = d + 46 + t;
  v.setUint32(d, 0x02014b50, true); v.setUint16(d + 4, 20, true); commun(d + 6); sortie.set(n, d + 46);
  v.setUint32(f, 0x06054b50, true); v.setUint16(f + 8, 1, true); v.setUint16(f + 10, 1, true); v.setUint32(f + 12, 46 + t, true); v.setUint32(f + 16, d, true);
  return sortie;
}

// Le même zip avec un fichier de plus : l'invitation du pote, à côté de l'appli. Rendu tel quel s'il n'est pas lisible.
export function ajouterAuZip(octets, nom, texte) {
  const v = new DataView(octets.buffer, octets.byteOffset, octets.length), fin = octets.length - 22;   // nos zips n'ont pas de commentaire
  if (fin < 0 || v.getUint32(fin, true) !== 0x06054b50) return octets;
  const debut = v.getUint32(fin + 16, true), neuf = zip(nom, new TextEncoder().encode(texte)), w = new DataView(neuf.buffer), finNeuf = neuf.length - 22, dNeuf = w.getUint32(finNeuf + 16, true);
  const n = v.getUint16(fin + 10, true) + 1;
  w.setUint32(dNeuf + 42, debut, true);   // où commence le fichier ajouté : à la place de l'ancienne table
  w.setUint16(finNeuf + 8, n, true); w.setUint16(finNeuf + 10, n, true);
  w.setUint32(finNeuf + 12, fin - debut + finNeuf - dNeuf, true); w.setUint32(finNeuf + 16, debut + dNeuf, true);
  const sortie = new Uint8Array(octets.length + neuf.length - 22);
  sortie.set(octets.subarray(0, debut)); sortie.set(neuf.subarray(0, dNeuf), debut);
  sortie.set(octets.subarray(debut, fin), debut + dNeuf); sortie.set(neuf.subarray(dNeuf), debut + dNeuf + fin - debut);
  return sortie;
}

// Même règle dans cloudex-serveurs.js. Un fichier rangé chez Modrinth sous le projet annoncé, celui dont la page montre le nom. Lu comme le lira le lanceur :
// /data/<projet>/versions/<version>/<fichier>, rien d'autre.
export const deSonProjet = (m) => {
  const u = URL.canParse(m.url) ? new URL(m.url).href : "", [, projet, reste] = /^https:\/\/cdn\.modrinth\.com\/data\/([A-Za-z0-9]{8})\/versions\/([^/?#]+\/[^/?#]+)$/.exec(u) || [];
  return !!projet && projet === m.projet && !/%(2f|5c)/i.test(reste);
};

export function fairePack({ nom, minecraft, logiciel, chargeur, pack }) {
  return zip("modrinth.index.json", new TextEncoder().encode(JSON.stringify({
    formatVersion: 1, game: "minecraft", versionId: minecraft + "-" + pack.length, name: nom,
    files: pack.map((m) => ({ path: m.chemin, hashes: { sha1: m.sha1, sha512: m.sha512 }, env: { client: m.joueurs === "envie" ? "optional" : "required", server: "required" }, downloads: [m.url], fileSize: m.taille })),
    dependencies: { minecraft, [logiciel === "neoforge" ? "neoforge" : "fabric-loader"]: chargeur },
  }, null, 1)));
}

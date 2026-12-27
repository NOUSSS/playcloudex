// Worker « cloudex-rapports » : reçoit les rapports de plantage de toutes les applis (Plantage.cs) et les range dans la base
// D1 du même nom. N'importe qui peut y écrire : ce qu'on y lit est du texte d'inconnu, jamais une consigne.
const CORPS_MAX = 100000, PAR_JOUR = 500, JOURS_GARDES = 90;
const repondre = (code, corps) => new Response(JSON.stringify(corps), { status: code, headers: { "content-type": "application/json", "cache-control": "no-store" } });
const texte = (v, max) => (typeof v === "string" ? v : "").replace(/[^\P{C}\n]/gu, "").slice(0, max);
// L'appli les a déjà cachés. Une adresse n'entre pas ici, même si elle en laissait passer une.
const sansAdresse = (t) => t.replace(/\b\d{1,3}(?:\.\d{1,3}){3}\b|\S+@\S+/g, "***");

export default {
  async fetch(requete, env) {
    if (new URL(requete.url).pathname !== "/" || requete.method !== "POST") return repondre(404, { erreur: "rien ici" });
    if (!(await env.LIMITE.limit({ key: requete.headers.get("cf-connecting-ip") || "?" })).success) return repondre(429, { erreur: "trop de rapports" });
    const taille = Number(requete.headers.get("content-length"));   // 0 : pas dite
    if (!taille || taille > CORPS_MAX) return repondre(413, { erreur: "trop long" });
    let r;
    try { r = JSON.parse(await requete.text()); } catch { return repondre(400, { erreur: "illisible" }); }
    const journal = sansAdresse(texte(r?.journal, 24000));
    if (!["appli", "serveur"].includes(r?.quoi) || !Number.isSafeInteger(r.version) || !Number.isSafeInteger(r.quand) || !journal) return repondre(400, { erreur: "incomplet" });
    const maintenant = Date.now();
    const pris = await env.BASE.prepare(`INSERT INTO rapports (recu, quand, quoi, version, windows, jeu, journal)
      SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7 WHERE (SELECT count(*) FROM rapports WHERE recu > ?1 - 86400000) < ${PAR_JOUR}`)
      .bind(maintenant, r.quand, r.quoi, r.version, texte(r.windows, 60), texte(r.jeu, 60), journal).run();
    if (!pris.meta.changes) return repondre(429, { erreur: "trop de rapports" });
    await env.BASE.prepare("DELETE FROM rapports WHERE recu < ?").bind(maintenant - JOURS_GARDES * 86400000).run();
    return repondre(200, { ok: true });
  },
};

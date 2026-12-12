// Hôte factice : remplace le C# de Cloudex.cs dans un navigateur ordinaire, pour voir et
// essayer l'interface (app/ui/index.html) sans Windows ni WebView2. Rien n'est lancé, rien ne
// part au cloud : mêmes exemples que « Cloudex.exe --apercu ». Chargé par servir.mjs avant le
// script de la page, il fournit window.chrome.webview (postMessage + évènement « message »).
(() => {
  const ecouteurs = [];
  const poster = (m) => setTimeout(() => ecouteurs.forEach((f) => f({ data: JSON.parse(JSON.stringify(m)) })), 0);
  const plusTard = (ms, f) => setTimeout(f, ms);
  const maintenant = () => Date.now();
  const historique = [];
  const journal = (l) => { historique.push(l); poster({ type: "console", lignes: [l] }); };
  const params = new URLSearchParams(location.search);

  const serveurs = [
    { id: "principal", nom: "Survie Lagon", jeu: "minecraft", tunnel: true,
      adresses: { java: "minecraft.exemple.com", bedrock: "exemple.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "creatif", nom: "Créatif", jeu: "minecraft", tunnel: true,
      adresses: { java: "creatif.exemple.com", bedrock: "creatif.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "test", nom: "Test", jeu: "minecraft", tunnel: false, adresses: {} },
    { id: "foret", nom: "La forêt", jeu: "sotf", tunnel: false, adresses: {} },
  ];
  // Prototype « reconnaître les jeux » (/jeux/) : un serveur Palworld en plus.
  if (params.has("jeux")) serveurs.splice(3, 0, { id: "pal", nom: "Palworld", jeu: "palworld", tunnel: false, adresses: {} });
  // Ce que le cloud dirait de chaque serveur : hébergé par un autre, ou libre.
  const autres = {
    creatif: { hebergeur: { pseudo: "lucas889", etat: "enligne" }, joueurs: ["lucas889", "Tom"], depuis: maintenant() - 25 * 60000 },
  };
  if (params.has("jeux")) autres.pal = { hebergeur: { pseudo: "Tom", etat: "enligne" }, joueurs: ["Tom", "Léa"], depuis: maintenant() - 40 * 60000 };
  const vide = params.has("vide");
  // ?s=<id> : ce serveur affiché, ce PC n'héberge pas.
  let actuel = vide ? null : serveurs.find((x) => x.id === params.get("s")) || serveurs[0];
  let etatLocal = vide || params.has("s") ? "arrete" : "enligne";   // ce PC : arrete, synchro, demarrage, enligne, arret, envoi
  let joueurs = ["Kenzo92", ".lucas889"];
  let debut = maintenant() - (72 * 60 + 14) * 1000;
  let detail = "Tunnel playit.gg prêt : tes potes peuvent se connecter.";
  let progression = null;

  const mode = () => {
    if (!actuel) return "libre";
    if (etatLocal !== "arrete") return "moi";
    return autres[actuel.id] ? "autre" : "libre";
  };
  const resume = (s) => {
    if (actuel && s.id === actuel.id && etatLocal !== "arrete")
      return { hebergeur: { pseudo: "Kenzo92", etat: etatLocal }, joueurs: joueurs.length, relais: false };
    const a = autres[s.id];
    return a ? { hebergeur: a.hebergeur, joueurs: a.joueurs.length, relais: false } : { hebergeur: null, envie: null };
  };

  // Qui peut entrer : une demande, un pote d'un nouvel endroit, la liste (comme --apercu).
  const t0 = Date.now();
  const acces = {
    actif: true,
    demandes: [{ pseudo: "Kevin_92", sorte: "nouveau", quand: t0 - 60000 }, { pseudo: "Tom", sorte: "endroit", quand: t0 - 240000 }],
    joueurs: [
      { pseudo: ".lucas889", bedrock: true, endroits: 0, appli: false, par: "déjà venu", quand: t0 },
      { pseudo: "Lucas_mc", bedrock: false, endroits: 2, appli: false, par: "Kenzo92", quand: t0 },
      { pseudo: "Kenzo92", bedrock: false, endroits: 2, appli: true, par: "appli", quand: t0 },
      { pseudo: "Tom", bedrock: false, endroits: 1, appli: false, par: "déjà venu", quand: t0 },
    ],
    refuses: [{ pseudo: "xX_Raider_Xx", par: "Kenzo92", quand: t0 - 86400000 }],
  };

  function envoyerEtat() {
    const m = mode(), a = actuel && autres[actuel.id];
    const sotf = actuel && actuel.jeu === "sotf";
    poster({
      type: "etat", etat: etatLocal, mode: m, detail,
      java: m === "moi" && etatLocal === "enligne" ? "exemple-tunnel.tun.ply.gg:65397" : null,
      bedrockHote: m === "moi" && actuel.tunnel ? "exemple.wdn.gg" : null, bedrockPort: m === "moi" && actuel.tunnel ? "443" : null,
      joueurs: m === "autre" ? a.joueurs : m === "moi" ? joueurs : [],
      maxJoueurs: 20, debut: m === "autre" ? a.depuis : m === "moi" && etatLocal === "enligne" ? debut : 0,
      playit: { etat: m === "moi" ? "ok" : "" }, sauvegarde: "12/12/2026 à 09:48",
      hebergeur: m === "autre" ? a.hebergeur : null, passage: null, reserve: null, relais: false, precharge: false,
      envies: [], acces: sotf ? null : acces, fermeture: false, pseudo: "Kenzo92",
      nuage: { pret: true, erreur: null, majMonde: maintenant() - 2 * 3600000, parQui: "Tom", majPersonnages: 0 },
      progression, alerte: null, envoiRate: false, maj: false,
      plugins: actuel && actuel.id === "principal" ? ["Geyser 2.12.0 (build 1265)", "ViaVersion 5.12.1"] : null,
      majPlugins: false, reglages: false, retour: false,
      consoles: { installees: !!(actuel && actuel.id === "principal"), compte: "Survie Lagon", alerte: null, connexion: null, ajout: false },
      serveur: actuel && { id: actuel.id, nom: actuel.nom, adresses: actuel.adresses, tunnel: actuel.tunnel,
                           relais: false, jeu: actuel.jeu, code: "EXEMPLE-CODE" },
      sotf: sotf ? { installee: null, jeuLance: false, lancer: false, partie: null, vide: false } : null,
      serveurs: (vide ? [] : serveurs).map((s) => ({ id: s.id, nom: s.nom, jeu: s.jeu, resume: resume(s) })),
      peutChanger: etatLocal === "arrete", codeRefuse: false, migration: false, admin: true, creation: false,
    });
  }

  // Une suite d'étapes, comme le ferait le vrai hébergement (en accéléré).
  function etapes(liste, fin) {
    const [premiere, ...reste] = liste;
    if (!premiere) { if (fin) fin(); return; }
    etatLocal = premiere.etat; detail = premiere.detail; progression = premiere.progression || null;
    if (premiere.journal) journal(premiere.journal);
    envoyerEtat();
    plusTard(premiere.ms || 1500, () => etapes(reste, fin));
  }

  const actions = {
    acces: ({ pseudo, decision }) => {
      const cle = pseudo.toLowerCase(), d = acces.demandes.find((x) => x.pseudo.toLowerCase() === cle);
      acces.demandes = acces.demandes.filter((x) => x !== d);
      if (decision === "accepter") {
        acces.refuses = acces.refuses.filter((x) => x.pseudo.toLowerCase() !== cle);
        if (!acces.joueurs.some((j) => j.pseudo.toLowerCase() === cle))
          acces.joueurs.push({ pseudo, bedrock: pseudo.startsWith("."), endroits: 1, appli: false, par: "Kenzo92", quand: Date.now() });
      } else if (decision === "refuser" && !(d && d.sorte === "endroit")) {
        acces.refuses.unshift({ pseudo, par: "Kenzo92", quand: Date.now() });
      } else if (decision === "retirer") {
        acces.joueurs = acces.joueurs.filter((j) => j.pseudo.toLowerCase() !== cle);
      }
      acces.joueurs.sort((x, y) => x.pseudo.localeCompare(y.pseudo, "fr", { sensitivity: "base" }));
      journal("[Appli] " + pseudo + " : " + decision + " (aperçu, rien n'est envoyé).");
      envoyerEtat();
    },
    pret() {
      envoyerEtat();
      poster({ type: "console", lignes: historique.slice() });
      if (!vide && historique.length === 0) {
        journal("[Appli] Aperçu dans un navigateur : rien n'est lancé, rien ne part au cloud.");
        journal("[playit] Tunnel playit.gg prêt.");
        journal("> say salut tout le monde");
      }
    },
    choisir(m) {
      const s = serveurs.find((x) => x.id === m.id);
      if (!s || etatLocal !== "arrete") return;
      actuel = s; detail = "Prêt."; joueurs = [];
      journal("[Appli] Serveur affiché : " + s.nom + ".");
      envoyerEtat();
    },
    demarrer() {
      if (mode() !== "libre") return;
      joueurs = [];
      etapes([
        { etat: "synchro", detail: "Récupération du monde…", journal: "[Appli] Récupération du monde depuis le cloud.",
          progression: { texte: "Récupération du monde", fait: 48e6, total: 120e6 } },
        { etat: "synchro", detail: "Récupération du monde…", progression: { texte: "Récupération du monde", fait: 120e6, total: 120e6 } },
        { etat: "demarrage", detail: "Démarrage du serveur…", journal: "[Server thread/INFO]: Starting minecraft server version 26.2", ms: 2000 },
        { etat: "enligne", detail: "Tunnel playit.gg prêt : tes potes peuvent se connecter.", journal: "[playit] Tunnel playit.gg prêt.", ms: 0 },
      ], () => { debut = maintenant(); envoyerEtat(); });
    },
    arreter() {
      if (mode() !== "moi") return;
      etapes([
        { etat: "arret", detail: "Arrêt du serveur…", journal: "> stop" },
        { etat: "envoi", detail: "Envoi du monde…", journal: "[Appli] Envoi du monde au cloud.",
          progression: { texte: "Envoi du monde", fait: 70e6, total: 120e6 } },
        { etat: "arrete", detail: "Prêt.", journal: "[Appli] Monde envoyé (génération 42).", ms: 0 },
      ], () => { joueurs = []; envoyerEtat(); });
    },
    commande(m) { journal("> " + m.texte); },
    code(m) { poster({ type: "codeResultat", ok: false, erreur: "pas dans l'aperçu du navigateur (code « " + m.texte + " »)" }); },
    joueurs(m) { poster({ type: "joueurs", serveur: actuel && actuel.id, erreur: "pas dans l'aperçu du navigateur" }); },
    lien(m) { if (m.texte) window.open(m.texte, "_blank"); },
    copier(m) { if (navigator.clipboard && m.texte) navigator.clipboard.writeText(m.texte).catch(() => {}); },
  };

  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener(type, f) { if (type === "message") ecouteurs.push(f); },
    postMessage(m) {
      console.log("[page → hôte]", m);
      const f = actions[m.action];
      if (f) f(m); else console.log("[hôte factice] action pas simulée :", m.action);
    },
  };
})();

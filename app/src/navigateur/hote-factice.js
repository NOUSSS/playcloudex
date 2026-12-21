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
  // Page du serveur dans l'appli : ?origineSite=http://localhost:8138 (relais du site qui la laisse
  // entrer dans un iframe, comme le fait le vrai site pour https://appli.survie).
  if (params.get("origineSite")) window.cloudexOrigineSite = params.get("origineSite");

  const serveurs = [
    { id: "principal", nom: "Survie Lagon", jeu: "minecraft", tunnel: true,
      adresses: { java: "minecraft.exemple.fr", bedrock: "exemple.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "creatif", nom: "Créatif", jeu: "minecraft", tunnel: true,
      adresses: { java: "creatif.exemple.fr", bedrock: "creatif.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "test", nom: "Test", jeu: "minecraft", tunnel: false, adresses: {} },
    { id: "foret", nom: "La forêt", jeu: "sotf", tunnel: false, adresses: {} },
    { id: "palworld", nom: "Palworld", jeu: "palworld", tunnel: true, relais: true,
      adresses: { palworld: "palworld.exemple.fr:19204", relaisPalworld: "relais.exemple.fr:19204" } },
  ];
  // Prototype « reconnaître les jeux » (/jeux/) : un serveur Palworld en plus.
  if (params.has("jeux")) serveurs.splice(3, 0, { id: "pal", nom: "Palworld", jeu: "palworld", tunnel: false, adresses: {} });
  // Ce que le cloud dirait de chaque serveur : hébergé par un autre, ou libre.
  const autres = {
    creatif: { hebergeur: { pseudo: "lucas889", etat: "enligne" }, joueurs: ["lucas889", "Tom"], depuis: maintenant() - 25 * 60000 },
  };
  if (params.has("jeux")) autres.pal = { hebergeur: { pseudo: "Tom", etat: "enligne" }, joueurs: ["Tom", "Léa"], depuis: maintenant() - 40 * 60000 };
  const vide = params.has("vide");
  // ?direct=actif|parefeu|upnp|coupee : connexion directe chez l'hôte (parefeu : « Héberger » ouvre
  // la fenêtre d'étapes).
  let etapeDirect = null;
  // Étapes simulées de la fenêtre « Connexion sans détour » (?echec : la box refuse à l'étape du port).
  const suiteDirect = (etapes) => {
    if (!etapes.length) return;
    const [e, ms] = etapes[0];
    plusTard(ms, () => { etapeDirect = e;
      if (e === "port" && params.has("echec")) { direct = "upnp"; envoyerEtat(); return; }
      if (e === "fini") direct = "actif";
      envoyerEtat(); suiteDirect(etapes.slice(1)); });
  };
  let direct = params.get("direct");
  let reglageDirect = false;
  const textesDirect = { upnp: "ta box n’ouvre pas de port toute seule", coupee: "tu l’as coupée" };
  let souci = params.has("souci");   // ?souci=antivirus : souci que « Corriger » règle
  let correction = false;
  const souciExe = (m) => souci && m === "moi" && etatLocal === "enligne" && params.get("souci") === "exe";
  // ?s=<id> : ce serveur affiché, ce PC n'héberge pas (sauf ?e=enligne) ; ?e=libre|autre|enligne :
  // chez personne, chez un autre, chez moi.
  let actuel = vide ? null : serveurs.find((x) => x.id === params.get("s")) || serveurs[0];
  const pal = () => !!(actuel && actuel.jeu === "palworld");
  if (actuel && params.get("e") === "autre" && !autres[actuel.id])
    autres[actuel.id] = { hebergeur: { pseudo: "Tom", etat: "enligne" }, joueurs: pal() ? ["Tom", "KenzoPD"] : ["Tom"], depuis: maintenant() - 40 * 60000 };
  let etatLocal = vide || ["libre", "autre"].includes(params.get("e")) || (params.has("s") && params.get("e") !== "enligne") ? "arrete" : "enligne";   // ce PC : arrete, synchro, demarrage, enligne, arret, envoi
  let joueurs = pal() ? ["nouss", "KenzoPD"] : ["Kenzo92", ".lucas889"];
  let debut = maintenant() - (72 * 60 + 14) * 1000;
  const majMonde = maintenant() - 2 * 3600000;   // fixe, comme dans l'appli tant que personne ne publie
  let detail = pal() ? "Adresse prête : tes potes peuvent se connecter." : "Tunnel playit.gg prêt : tes potes peuvent se connecter.";
  let progression = null;
  // ?vide-auto : ce PC héberge un serveur vide, qui s'arrêtera tout seul dans 1:45 (compte à rebours).
  let arretAuto = params.has("vide-auto") ? maintenant() + 105000 : null;
  if (arretAuto) joueurs = [];
  // &arrivee : quelqu'un se connecte 4 s plus tard, l'arrêt automatique est annulé.
  if (arretAuto && params.has("arrivee")) setTimeout(() => {
    arretAuto = null; joueurs = ["Tom"];
    journal("[Appli] Tom s'est connecté : arrêt automatique annulé, le serveur reste allumé.");
    envoyerEtat();
  }, 4000);
  // ?hote-parti : l'hôte quitte la partie (fenêtre « Tu as quitté la partie »), puis revient 3 s plus tard.
  if (params.has("hote-parti")) {
    setTimeout(() => {
      joueurs = joueurs.filter((j) => j !== "Kenzo92");
      journal("[Server thread/INFO]: Kenzo92 left the game");
      poster({ type: "hoteParti", restants: joueurs.length, minutes: 10 });
      envoyerEtat();
    }, 1500);
    setTimeout(() => {
      joueurs = joueurs.concat("Kenzo92");
      journal("[Server thread/INFO]: Kenzo92 joined the game");
      envoyerEtat();
    }, 4500);
  }
  let annulable = false, annule = false, debutDemarrage = 0, finAnnulation = 0;   // « Annuler » pendant la préparation d'un démarrage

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
      java: m === "moi" && etatLocal === "enligne" ? "exemple-java.tun.ply.gg:65397" : null,
      bedrockHote: m === "moi" && actuel.tunnel ? "exemple.wdn.gg" : null, bedrockPort: m === "moi" && actuel.tunnel ? "443" : null,
      joueurs: m === "autre" ? a.joueurs : m === "moi" ? joueurs : [],
      maxJoueurs: pal() ? 32 : 20, debut: m === "autre" ? a.depuis : m === "moi" && etatLocal === "enligne" ? debut : 0,
      playit: { etat: m === "moi" ? "ok" : "" }, sauvegarde: "12/12/2026 à 09:48",
      hebergeur: m === "autre" ? Object.assign({}, a.hebergeur, souci ? { souci: { code: "port", texte: "pare-feu ou box" } } : {}, { muet: params.has("muet") }) : null, passage: null, reserve: null, relais: false, precharge: false,
      // ?coupure : l'hôte d'avant a été coupé sans envoyer son monde (fenêtre de confirmation au clic sur Héberger).
      coupure: m === "libre" && params.has("coupure") ? { pseudo: "Tom", quand: maintenant() - 12 * 60000, envoi: maintenant() - 26 * 60000 } : null,
      // ?alerte=… : bandeau d'alerte de l'appli (texte libre).
      alerte: params.get("alerte"),
      arretAuto: mode() === "moi" && etatLocal === "enligne" ? arretAuto : null,
      annulable: annulable && !annule && etatLocal === "synchro" && maintenant() - debutDemarrage >= 1900,   // 2 s : un double clic n'annule pas
      envies: [], acces: sotf || pal() ? null : acces, fermeture: false, pseudo: "Kenzo92",
      // Réglages de l'installation (Instance, Nuage.cs) : ?site=… pour en essayer un autre.
      site: params.get("site") || "cloudex.exemple.fr", domaine: "exemple.fr",
      nuage: { pret: true, erreur: null, majMonde, parQui: "Tom", majPersonnages: 0 },
      progression, envoiRate: false, maj: false,
      // ?souci : l'adresse ne se connecte pas (diagnostic du PC chez l'hôte, sa cause chez les autres).
      // ?souci=exe : l'antivirus a retiré ou refusé rathole.exe (erreur de l'adresse, sans diagnostic).
      souciAdresse: !(souci && m === "moi" && etatLocal === "enligne") || params.get("souci") === "exe" ? null : params.get("souci") === "antivirus"
        ? { code: "filtre", probleme: "rathole.exe est bloqué sur ce PC.", corrigible: true,
            raison: "L'adresse répond à Cloudex mais pas à rathole.exe : un antivirus ou un pare-feu le filtre.",
            solution: "Clique sur « Corriger » (Windows demande ton accord)." }
        : { code: "port", probleme: "L'adresse est bloquée sur ce PC (port 2333).",
            raison: "Avast Antivirus, un pare-feu ou ta box bloque ce port.",
            solution: "Autorise rathole.exe dans Avast Antivirus, ou teste en partage de connexion du téléphone." },
      correction, erreurAntivirus: souciExe(m),
      directPropose: m === "libre" && direct === "parefeu",
      direct: direct && m === "moi" && (etatLocal === "enligne" || etapeDirect) && !pal() ? { etape: etapeDirect, etat: ["actif", "parefeu", "essai"].includes(direct) ? direct : "relais",
        raison: ["actif", "parefeu", "essai"].includes(direct) ? null : direct, texte: textesDirect[direct] || null, voulue: direct !== "coupee", reglage: reglageDirect } : null,
      erreurAdresse: souciExe(m) ? "L'antivirus bloque rathole.exe (app\\playit) : dans Sécurité Windows > Protection contre les virus et menaces > Historique de protection, autorise-le, puis relance le serveur." : null,
      plugins: actuel && actuel.id === "principal" ? ["Geyser 2.12.0 (build 1265)", "ViaVersion 5.12.1"] : null,
      majPlugins: false, reglages: false, retour: false,
      consoles: { installees: !!(actuel && actuel.id === "principal"), compte: "Survie Lagon", alerte: null, connexion: null, ajout: false },
      serveur: actuel && { id: actuel.id, nom: actuel.nom, adresses: actuel.adresses, tunnel: actuel.tunnel,
                           relais: !!actuel.relais, jeu: actuel.jeu, code: "EXEMPLE-CODE" },
      palworld: pal() ? { motDePasse: "ABCD-EFGH-JKMN", adresse: actuel.adresses.palworld, installe: true } : null,
      sotf: sotf ? { installee: null, jeuLance: false, lancer: false, partie: null, vide: false } : null,
      serveurs: (vide ? [] : serveurs).map((s) => ({ id: s.id, nom: s.nom, jeu: s.jeu, resume: resume(s) })),
      peutChanger: etatLocal === "arrete", codeRefuse: false, migration: false, admin: true, creation: false,
    });
  }

  // Une suite d'étapes, comme le ferait le vrai hébergement (en accéléré).
  let serie = 0;   // une annulation arrête la suite d'étapes en cours
  function etapes(liste, fin, n = ++serie) {
    const [premiere, ...reste] = liste;
    if (annule) {
      // Démarrage annulé : la place est rendue (comme DemarrageAbandonne).
      annule = annulable = false; etatLocal = "arrete"; finAnnulation = maintenant(); detail = "Démarrage annulé. Rien n'a changé."; progression = null;
      journal("[Appli] Démarrage annulé, place rendue : rien n'a été envoyé au cloud.");
      envoyerEtat();
      return;
    }
    if (premiere && premiere.etat !== "synchro") annulable = false;
    if (!premiere) { if (fin) fin(); return; }
    etatLocal = premiere.etat; detail = premiere.detail; progression = premiere.progression || null;
    if (premiere.journal) journal(premiere.journal);
    envoyerEtat();
    plusTard(premiere.ms || 1500, () => { if (n === serie) etapes(reste, fin, n); });
  }

  const actions = {
    // « Corriger » : la fenêtre d'accord de Windows, puis l'adresse se reconnecte.
    corriger() {
      correction = true;
      envoyerEtat();
      plusTard(2500, () => { correction = false; souci = false; journal("[playit] Correction : dossier de Cloudex ajouté aux exceptions de l'antivirus de Windows."); envoyerEtat(); });
    },
    // Connexion directe : règle du pare-feu (accord de Windows), puis active au prochain lancement.
    directParefeu() {
      reglageDirect = true;
      envoyerEtat();
      plusTard(2000, () => { reglageDirect = false; direct = "relance"; textesDirect.relance = "réglé : elle se fera au prochain lancement du serveur";
        journal("[Appli] Windows laisse entrer les joueurs : connexion directe au prochain lancement du serveur."); envoyerEtat(); });
    },
    directVoulue: ({ actif }) => { direct = actif ? "actif" : "coupee"; envoyerEtat(); },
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
      // ?lien : comme si un lien cloudex:// venait de proposer un serveur (question « Ajouter … ? »).
      if (params.has("lien")) poster({ type: "lienServeur", nom: params.get("lien") || "Le serveur de Tom" });
      // Palworld : le meilleur pal de chaque joueur (comme ChargerPalsJoueurs d'après la page du serveur).
      if (pal()) poster({ type: "palsJoueurs", serveur: actuel.id, pals: { nouss: "IceHorse_Dark", kenzopd: "FlowerPrince" } });
      poster({ type: "console", lignes: historique.slice() });
      if (!vide && historique.length === 0 && pal()) {
        journal("[Appli] Aperçu dans un navigateur : rien n'est lancé, rien ne part au cloud.");
        journal("[Palworld] SteamCMD : Success! App '2394010' already up to date.");
        journal("[Appli] Démarrage du serveur dédié Palworld…");
        journal("[Palworld] Setting breakpad minidump AppID = 2394010");
        journal("[Appli] Serveur Palworld prêt (version v1.0.5.102999).");
        journal("[playit] Tunnel prêt.");
        journal("[Palworld] nouss a rejoint la partie.");
        journal("[Palworld] KenzoPD a rejoint la partie.");
        journal("[Appli] Monde envoyé au cloud (3 fichier(s) modifié(s)).");
        journal("> say Bienvenue sur le serveur");
      } else if (!vide && historique.length === 0) {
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
    demarrer(m) {
      if (mode() !== "libre" || maintenant() - finAnnulation < 1900) return;   // double clic sur « Annuler »
      const avecDirect = m && m.direct;
      if (avecDirect) { direct = "essai"; etapeDirect = "windows"; plusTard(1200, () => { etapeDirect = "demarrage"; envoyerEtat(); }); }
      joueurs = [];
      annulable = true; annule = false; debutDemarrage = maintenant();
      plusTard(2000, envoyerEtat);
      etapes([
        { etat: "synchro", detail: "Récupération du monde…", journal: "[Appli] Récupération du monde depuis le cloud.",
          progression: { texte: "Récupération du monde", fait: 48e6, total: 120e6 }, ms: 2500 },
        { etat: "synchro", detail: "Récupération du monde…", progression: { texte: "Récupération du monde", fait: 120e6, total: 120e6 } },
        { etat: "demarrage", detail: "Démarrage du serveur…", journal: "[Server thread/INFO]: Starting minecraft server version 26.2", ms: 2000 },
        { etat: "enligne", detail: "Tunnel playit.gg prêt : tes potes peuvent se connecter.", journal: "[playit] Tunnel playit.gg prêt.", ms: 0 },
      ], () => { debut = maintenant(); envoyerEtat();
        if (avecDirect) suiteDirect([["port", 800], ["verif", 1500], ["adresse", 1500], ["fini", 1200]]); });
    },
    laisserTourner() {
      if (!arretAuto) return;
      arretAuto = null;
      journal("[Appli] Arrêt automatique repoussé : le serveur reste allumé (10 minutes de plus s'il reste vide).");
      envoyerEtat();
    },
    arreter() {
      if (mode() !== "moi") return;
      arretAuto = null;
      if (etatLocal === "synchro" && annulable) {
        if (maintenant() - debutDemarrage < 1900) return;   // double clic sur « Héberger chez moi »
        // Comme AnnulerDemarrage : la récupération du monde est coupée tout de suite, la place rendue.
        annule = true; journal("[Appli] Démarrage annulé.");
        etapes([], null);
        return;
      }
      etapes([
        { etat: "arret", detail: "Arrêt du serveur…", journal: "> stop" },
        { etat: "envoi", detail: "Envoi du monde…", journal: "[Appli] Envoi du monde au cloud.",
          progression: { texte: "Envoi du monde", fait: 70e6, total: 120e6 } },
        { etat: "arrete", detail: "Prêt.", journal: "[Appli] Monde envoyé (génération 42).", ms: 0 },
      ], () => { joueurs = []; envoyerEtat(); });
    },
    commande(m) { journal("> " + m.texte); },
    // Dialogue « Créer un serveur » : comme --apercu (versions, emplacements du relais, mondes Palworld de ce PC).
    infosCreation() {
      poster({ type: "infosCreation", versions: ["26.3", "26.2", "26.1.2", "1.21.11"], ids: serveurs.map((x) => x.id).filter((x) => x !== "palworld"),
        relais: 6, libres: [], adresses: [], tunnels: 2, max: 2,
        mondesPalworld: [
          { chemin: "C:\\dev\\Cloudex\\app\\palserver\\Pal\\Saved\\SaveGames\\0\\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F", monde: "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F",
            date: maintenant() - 4 * 3600000, taille: 2741310, joueurs: 2, coop: false },
          { chemin: "C:\\Users\\Moi\\AppData\\Local\\Pal\\Saved\\SaveGames\\76561190000000001\\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D", monde: "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D",
            date: maintenant() - 108 * 86400000, taille: 412000, joueurs: 1, coop: true },
        ] });
    },
    lienServeur(m) { journal("[Appli] Aperçu : serveur proposé par un lien " + (m.ok ? "accepté." : "refusé.")); },
    code(m) { poster({ type: "codeResultat", ok: false, erreur: "pas dans l'aperçu du navigateur (code « " + m.texte + " »)" }); },
    joueurs(m) { poster({ type: "joueurs", serveur: actuel && actuel.id, erreur: "pas dans l'aperçu du navigateur" }); },
    // Onglet Sauvegardes : comme --apercu (générations du cloud, une sauvegarde de ce PC).
    sauvegardes() {
      const t = maintenant(), qui = ["Kenzo92", "Lea481", "Kenzo92", "Lea481"];
      const liste = [0, 1, 2, 3, 4].map((i) => ({ id: "g:" + (131 - i), date: t - i * 900000, par: qui[i % 4], cloud: true, pc: i === 0, actuelle: i === 0 }));
      liste.push({ id: "p:conflit-1", date: t - 30 * 3600000, par: "Kenzo92", cloud: false, pc: true, actuelle: false, sorte: "conflit" });
      poster({ type: "sauvegardes", serveur: actuel && actuel.id, erreur: null, taillePc: 812e6, liste });
    },
    revenir(m) { journal("[Appli] Aperçu : retour à la sauvegarde " + m.id + " (rien n'est envoyé)."); poster({ type: "retour", erreur: null }); },
    // Même filtre que OuvrirLien (Cloudex.cs) : un lien refusé là-bas se voit ici dans la console.
    lien(m) {
      const permis = /^https:\/\/([a-z0-9-]+\.)?exemple\.fr(\/[a-z0-9-]*)?(#joueur\/[A-Za-z0-9_.~%-]{1,120})?$/;
      if (permis.test(m.url || "")) window.open(m.url, "_blank");
      else console.warn("[hôte factice] lien refusé par le filtre de l'appli : " + m.url);
    },
    copier(m) { if (navigator.clipboard && m.texte) navigator.clipboard.writeText(m.texte).catch(() => {}); },
  };

  // Pour les bancs (app/src/tests/banc-interface.mjs) : renvoyer l'état, ou poster un message à la page.
  window.hoteFactice = { poster, envoyerEtat };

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

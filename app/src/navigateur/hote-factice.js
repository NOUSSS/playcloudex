// Hôte factice : remplace le C# dans un navigateur ordinaire, pour essayer app/ui/index.html sans Windows.
// Rien n'est lancé. Chargé par servir.mjs avant le script de la page, il fournit window.chrome.webview.
(() => {
  const ecouteurs = [];
  const poster = (m) => setTimeout(() => ecouteurs.forEach((f) => f({ data: JSON.parse(JSON.stringify(m)) })), 0);
  const plusTard = (ms, f) => setTimeout(f, ms);
  const maintenant = () => Date.now();
  const historique = [];
  const journal = (l) => { historique.push(l); poster({ type: "console", lignes: [l] }); };
  const params = new URLSearchParams(location.search);
  // Page du serveur dans l'appli : ?origineSite=http://localhost:8138 (copie du site qui la laisse
  // entrer dans un iframe, comme le fait le vrai site pour https://appli.survie).
  if (params.get("origineSite")) window.cloudexOrigineSite = params.get("origineSite");

  // Sorti du vrai tri (Plantage.Tri) sur un journal inventé.
  const RAPPORT = [
    "2026-12-24 21:02:11 [Appli] Serveur affiché : Survie ***.",
    "2026-12-24 21:02:14 [Appli] Démarrage du serveur…",
    "2026-12-24 21:02:14 [Appli] Lancement de Paper : démarrage rapide.",
    "2026-12-24 21:02:41 [Appli] Adresse prête, tes potes peuvent se connecter.",
    "2026-12-24 21:03:20 [Appli] *** arrive pour la première fois sur Survie ***.",
    "2026-12-24 21:05:02 > ***",
    "2026-12-24 21:12:43 [Appli] Monde envoyé au cloud (14 fichier(s) modifié(s)).",
    "2026-12-24 21:14:08 [Appli] Erreur fatale (autre fil) : System.IO.IOException: Le *** ne peut pas *** au fichier 'C:\\Users\\***\\Cloudex\\serveurs\\***\\world\\level.dat', *** il est en cours d'*** par un autre ***.",
    "   at System.IO.__Error.WinIOError(Int32 errorCode, String maybeFullPath)",
    "   at System.IO.File.ReadAllBytes(String path)",
    "   at Cloudex.SynchroServeur.Preparer(Manifeste m)",
    "   at System.Threading.ThreadHelper.ThreadStart()",
    "2026-12-24 21:14:08 [Appli] L'appli va se fermer : arrêt du serveur de jeu pour qu'il enregistre le monde.",
  ].join("\n");

  const serveurs = [
    { id: "principal", nom: "Survie Lagon", jeu: "minecraft", joignable: true,
      adresses: { java: "minecraft.exemple.fr", bedrock: "exemple.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "creatif", nom: "Créatif", jeu: "minecraft", joignable: true,
      adresses: { java: "creatif.exemple.fr", bedrock: "creatif.wdn.gg", portBedrock: "443", nethernet: true } },
    { id: "test", nom: "Test", jeu: "minecraft", joignable: false, adresses: {} },
    { id: "palworld", nom: "Palworld", jeu: "palworld", joignable: true,
      adresses: { palworld: "palworld.exemple.fr:19204" } },
  ];
  // Ce que le cloud dirait de chaque serveur : hébergé par un autre, ou libre.
  const autres = {
    creatif: { hebergeur: { pseudo: "lucas889", etat: "enligne" }, joueurs: ["lucas889", "Tom"], depuis: maintenant() - 25 * 60000 },
  };
  // ?installer : Cloudex tout neuf (installation guidée), sans cloud ni serveur. Embûches, dans l'ordre
  // de la liste : ?installer=comptes,carte,mail,erreur ; « retrouvee » : une installation qui a déjà ses serveurs.
  const embuches = (params.get("installer") || "").split(",");
  let neuf = params.has("installer"), guidee = params.has("domaines"), suiteInstall = 0, pageInstall = null;
  // ?vide&invitation : téléchargé depuis une invitation, le serveur arrive tout seul (« refus » : code qui ne marche plus).
  let invitation = params.has("invitation");
  let vide = params.has("vide") || neuf;
  // ?potes : n'a que rejoint, « Créer mon serveur » relance sur ?installer&ailleurs, « Retour » revient ici. ?ailleurs : ce PC a
  // aussi les serveurs d'un pote, dans un autre cloud (Groupes.cs).
  const potes = params.has("potes"), ailleurs = params.has("ailleurs") ? [{ groupe: "cloudex-7f3k2p", id: "bande", nom: "La bande", jeu: "minecraft", aMoi: false }, { groupe: "cloudex-7f3k2p", id: "pals", nom: "Les pals", jeu: "palworld", aMoi: false }] : [];
  // ?domaines=pret,desec,reconnecter,refus : création d'un serveur sur une installation guidée, avec un domaine déjà
  // relié, une adresse deSEC, la connexion à Cloudflare expirée, ou une première image deSEC mal recopiée.
  const casDomaines = (params.get("domaines") || "").split(",");
  const domaines = casDomaines.includes("reconnecter") ? [] : [{ nom: "exemple.fr", chez: "cloudflare", zone: "z1", pret: casDomaines.includes("pret") }, { nom: "kenzo-jeux.com", chez: "cloudflare", zone: "z2", pret: false }];
  if (casDomaines.includes("desec")) domaines.push({ nom: "kenzo.dedyn.io", chez: "desec", zone: null, pret: true });
  let suiteDomaine = 0, reconnecter = casDomaines.includes("reconnecter"), attenteDesec = null, refusCaptcha = casDomaines.includes("refus");
  const posterDomaine = (m) => poster(Object.assign({ type: "domaine" }, m));
  const infosDomaines = () => plusTard(300, () => posterDomaine({ infos: { domaines: JSON.parse(JSON.stringify(domaines)), reconnecter, attenteDesec } }));
  // Adresse du site (?stockage= ou ?installer) : ?siteCas=aucun (pas de domaine), expire, pris (nom déjà utilisé), pose
  // (déjà sur un domaine) ou ancien (cloud d'avant cette fonction).
  const casSite = params.get("siteCas") || "", ORIGINE = "cloudex-web.cloudex-7f3k2p.workers.dev";
  let siteChoisi = casSite === "pose" ? "cloudex.exemple.fr" : null, siteExpire = casSite === "expire", suiteSite = 0;
  const posterSite = (m) => poster(Object.assign({ type: "site" }, m));
  const infosSite = () => plusTard(200, () => posterSite({ infos: casSite === "ancien" ? null : { site: siteChoisi, origine: ORIGINE, reconnecter: siteExpire,
    domaines: casSite === "aucun" || siteExpire ? [] : [{ nom: "exemple.fr", zone: "z1" }, { nom: "kenzo-jeux.com", zone: "z2" }] } }));
  // ?stockage=plein|presque|ok : Mon compte > Stockage (installation guidée) ; expire : connexion à Cloudflare
  // expirée ; ancien : Worker d'avant cette page ; refus : le changement de jours échoue.
  const sto = params.get("stockage");
  let joursSto = 30, cacheSto = 1.2e9, stoExpire = sto === "expire";
  // ?manques=exact|recul|impossible|occupe : des fichiers du monde effacés dans R2, et ce que « Réparer » y trouve.
  // ?cloudPerdu=registre|seau : la liste des serveurs ou le stockage effacé (&joueur : vu par quelqu'un qui n'est pas l'admin).
  let manques = params.get("manques"), reparation = false, cloudPerdu = params.get("cloudPerdu");
  const PART_STO = { 3: .13, 7: .3, 14: .55, 30: 1, 90: 1 }, ECHELLE_STO = sto === "presque" ? .36 : sto === "ok" ? .1 : 1;
  const placeSto = () => serveurs.concat({ id: "vieux", nom: "Ancien monde", supprime: true }).map((s, i) => ({ id: s.id, nom: s.nom, supprime: !!s.supprime, monde: [3.1e9, 1.9e9, 6e8, 2e8][i % 4] * ECHELLE_STO,
    versions: Object.fromEntries([3, 7, 14, 30, 90].filter((j) => j <= joursSto).map((j) => [j, [11.1e9, 4.9e9, 2.3e9, 6e8][i % 4] * PART_STO[j] * ECHELLE_STO])) }));
  const totalSto = () => placeSto().reduce((n, s) => n + s.monde + s.versions[joursSto], 0);
  const posterSto = (m) => poster(Object.assign({ type: "stockage" }, m));
  const cloudflareSto = () => { posterSto({ cloudflare: stoExpire ? { erreur: null } : { mondes: totalSto(), envois: 312000, lectures: 1400000, appels: 18400 } }); envoyerEtat(); };
  // ?direct=actif|parefeu : connexion directe chez l'hôte (parefeu : « Héberger » ouvre la fenêtre d'étapes).
  let etapeDirect = null;
  // Étapes simulées de la fenêtre « Ouverture à tes potes » (?echec : la box refuse à la dernière étape).
  const suiteDirect = (etapes) => {
    if (!etapes.length) return;
    const [e, ms] = etapes[0];
    plusTard(ms, () => { etapeDirect = e;
      if (e === "verif" && params.has("echec")) { direct = "upnp"; envoyerEtat(); return; }
      if (e === "fini") direct = "actif";
      envoyerEtat(); suiteDirect(etapes.slice(1)); });
  };
  let direct = params.get("direct");
  // ?box=upnp|port|ferme|ip|mobile|vpn|parefeu|ipv6 (et ?fai=free|orange|bouygues|sfr|free-mobile) :
  // « Héberger » trouve la box fermée. « Ouvrir » ou « Autoriser » la règle 2,5 s plus tard ; ?box=ok : ouverte.
  const casBox = params.get("box");
  let box = null, boxPassee = false;
  const reglerBox = () => plusTard(2500, () => {
    if (!box || box.etat !== "bloque") return;
    box = { etat: "regle" }; envoyerEtat();
    plusTard(1800, passerBox);
  });
  const passerBox = () => { if (!box) return; box = null; boxPassee = true; actions.demarrer(); };
  const textesDirect = { upnp: "ta box n’ouvre pas de port toute seule" };
  let souci = params.has("souci");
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
  let detail = "Adresse prête, tes potes peuvent se connecter.";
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
    return a ? { hebergeur: a.hebergeur, joueurs: a.joueurs.length, relais: false } : { hebergeur: null };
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
    poster({
      type: "etat", etat: etatLocal, mode: m, detail,
      bedrockHote: m === "moi" && actuel.joignable ? "exemple.wdn.gg" : null, bedrockPort: m === "moi" && actuel.joignable ? "443" : null,
      joueurs: m === "autre" ? a.joueurs : m === "moi" ? joueurs : [],
      maxJoueurs: pal() ? 32 : 20, debut: m === "autre" ? a.depuis : m === "moi" && etatLocal === "enligne" ? debut : 0,
      adresseEtat: m === "moi" ? "ok" : "", sauvegarde: "12/12/2026 à 09:48",
      hebergeur: m === "autre" ? Object.assign({}, a.hebergeur, souci ? { souci: { code: "box", texte: "box fermée" } } : {}, { muet: params.has("muet") }) : null, passage: null, reserve: null, relais: false, precharge: false,
      // ?coupure : l'hôte d'avant a été coupé sans envoyer son monde (fenêtre de confirmation au clic sur Héberger).
      coupure: m === "libre" && params.has("coupure") ? { pseudo: "Tom", quand: maintenant() - 12 * 60000, envoi: maintenant() - 26 * 60000 } : null,
      // ?alerte=… : bandeau d'alerte de l'appli (texte libre).
      alerte: params.get("alerte"),
      arretAuto: mode() === "moi" && etatLocal === "enligne" ? arretAuto : null,
      annulable: annulable && !annule && etatLocal === "synchro" && maintenant() - debutDemarrage >= 1900,   // 2 s : un double clic n'annule pas
      acces: pal() ? null : acces, fermeture: false, pseudo: "Kenzo92",
      // Réglages de l'installation (Instance, Nuage.cs) : ?site=… pour en essayer un autre.
      site: params.get("site") || (sto || params.has("installer") ? siteChoisi || ORIGINE : "cloudex.exemple.fr"), domaine: "exemple.fr",
      // Mon compte (Compte.cs) : l'appli sait joindre cloudex-mcp.
      compte: true, stockage: sto ? (stoExpire ? 0 : totalSto()) : null,
      nuage: { pret: !neuf, installable: params.has("installer"), guidee, erreur: null, majMonde, parQui: "Tom" },
      progression, envoiRate: false, maj: false,
      // ?souci : personne n'entre (ce qui cloche chez l'hôte, sa cause chez les autres).
      souciAdresse: souci && m === "moi" && etatLocal === "enligne" ? { code: "box", probleme: "Tes potes ne peuvent pas entrer.",
        raison: "Ta box n’ouvre pas de port toute seule.", solution: "Relance le serveur : Cloudex te montre quoi régler sur ta box." } : null,
      box,
      directPropose: m === "libre" && direct === "parefeu",
      direct: direct && m === "moi" && (etatLocal === "enligne" || etapeDirect) && !pal() ? { etape: etapeDirect, etat: ["actif", "parefeu", "essai"].includes(direct) ? direct : "bloque",
        raison: ["actif", "parefeu", "essai"].includes(direct) ? null : direct, texte: textesDirect[direct] || null } : null,
      plugins: actuel && actuel.id === "principal" ? ["Geyser 2.12.0 (build 1265)", "ViaVersion 5.12.1"] : null,
      majPlugins: false, reglages: false, retour: false,
      consoles: { installees: !!(actuel && actuel.id === "principal"), compte: "Survie Lagon", alerte: null, connexion: null, ajout: false },
      serveur: actuel && { id: actuel.id, nom: actuel.nom, adresses: actuel.adresses, joignable: actuel.joignable, jeu: actuel.jeu, code: "EXEMPLE-CODE" },
      palworld: pal() ? { motDePasse: "ABCD-EFGH-JKMN", adresse: actuel.adresses.palworld, installe: true } : null,
      serveurs: (vide ? [] : serveurs).map((s) => ({ id: s.id, nom: s.nom, jeu: s.jeu, resume: resume(s) })),
      peutChanger: etatLocal === "arrete", codeRefuse: false, migration: false, invitation, admin: !potes,
      reparation: manques || reparation ? { manques: manques ? 4 : 0, enCours: reparation } : null, cloudPerdu, cloudPerduAdmin: !potes && !params.has("joueur"), creation: false, chezMoi: potes, ailleurs,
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

  // Réglages du serveur, comme lus dans le monde ou chez l'hôte. En marche, les comptes attendent un redémarrage.
  const reglages = { logo: "jeux/minecraft.png", redemarrage: [], enDirect: true, plugins: ["Chunky-Bukkit-1.4.40.jar", "Cloudex.jar", "floodgate-spigot.jar", "Geyser-Spigot.jar", "MCXboxBroadcastExtension.jar", "SkinsRestorer.jar", "ViaBackwards-5.5.1.jar", "ViaVersion-5.5.1.jar"],
    valeurs: { description: "Le serveur des potes", verifComptes: false, joueursMax: 20, distanceVue: 10, distanceSimulation: 10, difficulte: "normal", mode: "survival", hardcore: false, sommeil: 100,
      pvp: true, garderInventaire: false, monstres: true, phantoms: true, nether: true, blocsCommande: false } };

  let rapportRate = /rate/.test(params.get("rapport") || "");
  const relancer = (recherche) => plusTard(600, () => { location.search = recherche; });
  const actions = {
    rapport({ oui }) {
      if (!oui) return poster({ type: "rapport", fini: true });
      if (rapportRate) { rapportRate = false; return plusTard(600, () => poster({ type: "rapport", rate: true })); }
      plusTard(600, () => { poster({ type: "rapport", envoye: true }); plusTard(1200, () => poster({ type: "rapport", fini: true })); });
    },
    creerChezMoi() { relancer("?installer&ailleurs"); },
    revenirAuGroupe() { relancer("?potes&s=principal"); },
    ouvrirAilleurs({ id }) { if (params.has("refus")) poster({ type: "lienServeur", titre: "Pas tout de suite", refus: "Ce PC s'occupe d'un serveur (Survie Lagon). Réessaie quand il aura fini." }); else journal("[Appli] Autre groupe : " + id); },
    directParefeu() { if (box) { box.reglage = true; envoyerEtat(); reglerBox(); } },
    diagnostic() { souci = false; envoyerEtat(); },
    donnerAdresse() { plusTard(900, () => { actuel.joignable = true; poster({ type: "adresse", fini: true }); envoyerEtat(); }); },
    boxOuvrir() { reglerBox(); },
    boxAnnuler() { box = null; envoyerEtat(); },
    boxPasser() { passerBox(); },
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
      if (invitation) plusTard(2500, () => {
        invitation = false;
        if (params.get("invitation") === "refus") poster({ type: "codeResultat", ok: false, erreur: "Cette invitation ne marche pas. Demande un nouveau lien à ton pote." });
        else { vide = false; actuel = serveurs[0]; }
        envoyerEtat();
      });
      envoyerEtat();
      // ?rapport=appli ou serveur : ouverte après un plantage. « rate » en plus : l'envoi échoue la première fois.
      const plante = params.get("rapport");
      if (plante) poster({ type: "rapport", rapport: { quoi: /serveur/.test(plante) ? "serveur" : "appli", quand: maintenant() - 3600000, version: 151, windows: "Windows 11 25H2 (26200.7462)",
        jeu: /palworld/.test(plante) ? "Palworld" : "Minecraft 26.3", journal: RAPPORT } });
      if (neuf && ailleurs.length) poster({ type: "ecran", nom: "connexion" });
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
        journal("[Appli] Adresse prête, tes potes peuvent se connecter.");
        journal("[Palworld] nouss a rejoint la partie.");
        journal("[Palworld] KenzoPD a rejoint la partie.");
        journal("[Appli] Monde envoyé au cloud (3 fichier(s) modifié(s)).");
        journal("> say Bienvenue sur le serveur");
      } else if (!vide && historique.length === 0) {
        journal("[Appli] Aperçu dans un navigateur : rien n'est lancé, rien ne part au cloud.");
        journal("[Appli] Adresse prête, tes potes peuvent se connecter.");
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
      if (casBox && !boxPassee) {
        if (box) return;
        box = { etat: "essai" }; envoyerEtat();
        plusTard(1200, () => {
          if (casBox === "ok") { passerBox(); return; }
          box = { etat: "bloque", cas: casBox, fai: params.get("fai"), page: ["upnp", "port", "ferme", "ip"].includes(casBox), externe: 25602, interne: 25005, proto: pal() ? "TCP et UDP" : "TCP", ip: "192.168.1.42" };
          envoyerEtat();
        });
        return;
      }
      boxPassee = false;
      const avecDirect = m && m.direct;
      if (avecDirect) { direct = "essai"; etapeDirect = "windows"; plusTard(1200, () => { etapeDirect = "port"; envoyerEtat(); }); plusTard(4000, () => { if (etapeDirect === "port") { etapeDirect = "demarrage"; envoyerEtat(); } }); }
      joueurs = [];
      annulable = true; annule = false; debutDemarrage = maintenant();
      plusTard(2000, envoyerEtat);
      etapes([
        { etat: "synchro", detail: "Récupération du monde…", journal: "[Appli] Récupération du monde depuis le cloud.",
          progression: { texte: "Récupération du monde", fait: 48e6, total: 120e6 }, ms: 2500 },
        { etat: "synchro", detail: "Récupération du monde…", progression: { texte: "Récupération du monde", fait: 120e6, total: 120e6 } },
        { etat: "demarrage", detail: "Démarrage du serveur…", journal: "[Server thread/INFO]: Starting minecraft server version 26.2", ms: 2000 },
        { etat: "enligne", detail: "Adresse prête, tes potes peuvent se connecter.", journal: "[Appli] Adresse prête, tes potes peuvent se connecter.", ms: 0 },
      ], () => { debut = maintenant(); envoyerEtat();
        if (avecDirect) suiteDirect([["verif", 800], ["fini", 1500]]); });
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
    // Dialogue « Créer un serveur » : comme --apercu (versions, mondes de ce PC). ?sans-monde : aucun.
    infosCreation() {
      if (guidee) infosDomaines();
      poster({ type: "infosCreation", versionConseillee: "26.3", versions: ["26.4.1", "26.4", "26.3", "26.2", "26.1.2", "1.21.11", "1.21.9"], ids: serveurs.map((x) => x.id).filter((x) => x !== "palworld"),
        mondes: params.has("sans-monde") ? [] : [
          { jeu: "minecraft", chemin: "C:\\Users\\Moi\\AppData\\Roaming\\.minecraft\\saves\\Survie solo", nom: "Survie solo", version: "26.2", taille: 312e6, date: maintenant() - 20 * 3600000, refus: null },
          { jeu: "palworld", chemin: "C:\\Users\\Moi\\AppData\\Local\\Pal\\Saved\\SaveGames\\76561190000000001\\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D", monde: "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5D",
            date: maintenant() - 2 * 86400000, taille: 3112000, joueurs: 2, coop: true, steam: "76561190000000001" },
          { jeu: "palworld", chemin: "C:\\dev\\Cloudex\\app\\palserver\\Pal\\Saved\\SaveGames\\0\\3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F", monde: "3A1F0C9B7E2D4A6B8C5D1E0F2A3B4C5F",
            date: maintenant() - 4 * 86400000, taille: 2741310, joueurs: 2, coop: false, deja: { id: "palworld", nom: "Palworld" } },
          { jeu: "minecraft", chemin: "C:\\Users\\Moi\\AppData\\Roaming\\.minecraft\\saves\\Chateau", nom: "Château", version: "1.21.10", taille: 96e6, date: maintenant() - 40 * 86400000, refus: null },
          { jeu: "minecraft", chemin: "C:\\Users\\Moi\\AppData\\Roaming\\.minecraft\\saves\\Usine", nom: "Usine", version: "1.21.1", taille: 540e6, date: maintenant() - 90 * 86400000, refus: "Mods Forge : il perdrait ses blocs" },
        ] });
    },
    domaine(m) {
      const moi = m.faire === "page" ? suiteDomaine : ++suiteDomaine, etape = (ms, f) => plusTard(ms, () => { if (moi === suiteDomaine) f(); });
      const pret = (nom, chez) => {
        const d = domaines.find((x) => x.nom === nom);
        if (d) d.pret = true; else if (nom) domaines.push({ nom, chez, zone: null, pret: true });
        posterDomaine({ pret: nom });
        infosDomaines();
      };
      const attente = params.has("lent") ? 60000 : 1500;
      // ?mail : le lien du mail n'est cliqué que sur demande (ouvrirMail, banc-interface.mjs), pas après un délai.
      const mail = (f) => { if (params.has("mail")) window.ouvrirMail = () => etape(0, f); else etape(attente, f); };
      if (m.faire === "cloudflare") {
        posterDomaine({ attend: "travail" });
        etape(400, () => posterDomaine({ attend: "navigateur" }));
        etape(attente, () => pret(m.nom, "cloudflare"));
      } else if (m.faire === "reconnecter") {
        posterDomaine({ attend: "navigateur" });
        etape(attente, () => { reconnecter = false; domaines.push({ nom: "exemple.fr", chez: "cloudflare", zone: "z1", pret: false }); pret(null); });
      } else if (m.faire === "captcha") {
        const c = document.createElement("canvas"), g = c.getContext("2d");
        c.width = 150; c.height = 60;
        g.fillStyle = "#fff"; g.fillRect(0, 0, 150, 60); g.fillStyle = "#333"; g.font = "32px serif"; g.fillText("K7F2Q", 18, 42);
        etape(300, () => posterDomaine({ captcha: { id: "c" + moi, image: c.toDataURL().split(",")[1] } }));
      } else if (m.faire === "inscrire") etape(500, () => {
        if (refusCaptcha) { refusCaptcha = false; posterDomaine({ erreur: "Les lettres ne correspondent pas à l'image. Essaie avec celle-ci." }); return; }
        attenteDesec = { nom: m.nom, mail: m.mail };
        posterDomaine({ attend: "mail" });
        mail(() => { attenteDesec = null; pret(m.nom + ".dedyn.io", "desec"); });
      });
      else if (m.faire === "attendre") { posterDomaine({ attend: "mail" }); mail(() => { attenteDesec = null; pret(m.nom + ".dedyn.io", "desec"); }); }
      else if (m.faire === "compte") etape(500, () => m.motDePasse === "faux" ? posterDomaine({ erreur: "deSEC refuse ce mail ou ce mot de passe." }) : pret(m.nom + ".dedyn.io", "desec"));
      else if (m.faire === "infos") infosDomaines();
      else if (m.faire === "arreter" && m.oublier) attenteDesec = null;
    },
    lienServeur(m) { journal("[Appli] Aperçu : serveur proposé par un lien " + (m.ok ? "accepté." : "refusé.")); },
    ouvrirServeur(m) { actions.choisir(m); },
    choisirMonde() { poster({ type: "mondeChoisi", erreur: "pas de monde Minecraft ni Palworld dans ce dossier" }); },
    creer(m) {
      const pal = m.jeu === "palworld", e = (etape, texte, fait, total) => poster({ type: "creation", etape, texte, fait, total });
      [["verif", "Vérification du nom et de l'adresse…"], ["telechargement", pal ? "Installation du serveur dédié Palworld…" : "1/5 : Paper " + m.version + "…", 40, 100],
        ["lancement", m.source ? "Copie du monde (l'original n'est pas touché)…" : "Premier lancement…"], ["enregistrement", "Enregistrement du serveur…"]]
        .forEach((x, i) => plusTard(700 * i, () => e(...x)));
      plusTard(2800, () => { serveurs.push({ id: m.id, nom: m.nom, jeu: pal ? "palworld" : "minecraft", joignable: true, adresses: {} });
        poster({ type: "creation", fini: true, code: "ABCD-EFGH-JKMN", adresse: m.id + "." + (m.domaine || "exemple.fr"), site: "https://cloudex.exemple.fr/" + m.id }); envoyerEtat(); });
    },
    code(m) {
      // La phrase de compte (4 mots) ramène tous les serveurs ; « faux » dedans : refusée.
      if ((String(m.texte).match(/\p{L}+/gu) || []).length === 4) {
        plusTard(700, () => {
          if (/faux/i.test(m.texte)) { poster({ type: "codeResultat", ok: false, erreur: "Cette phrase n'ouvre aucun compte." }); return; }
          const revenus = vide ? serveurs.length : 0;
          if (vide) { vide = false; actuel = serveurs[0]; }
          envoyerEtat();
          poster({ type: "codeResultat", ok: true, serveurs: revenus });
        });
        return;
      }
      if (neuf) {
        const bon = /^ABCD-EFGH-JKMN@cloudex-7f3k2p$/i.test(String(m.texte).trim());
        plusTard(700, () => {
          if (bon) { neuf = false; guidee = true; vide = false; actuel = serveurs[0]; envoyerEtat(); }
          poster({ type: "codeResultat", ok: bon, erreur: String(m.texte).includes("@") ? "Cette invitation ne marche pas. Demande un nouveau lien à ton pote." : "Il faut le lien d'invitation complet. Demande-le à ton pote." });
        });
        return;
      }
      poster({ type: "codeResultat", ok: false, erreur: "pas dans l'aperçu du navigateur (code « " + m.texte + " »)" });
    },
    reglages() { poster(Object.assign({ type: "reglages", serveur: actuel && actuel.id, generation: 1 }, structuredClone(reglages))); },
    reglagesOuverts() {},
    changerReglages(m) {
      plusTard(700, () => {
        if (params.has("reglagesRates")) return poster({ type: "reglagesChanges", erreur: "le cloud ne répond pas", enMarche: false, redemarrage: [] });
        const enMarche = mode() !== "libre", redemarrage = enMarche && "verifComptes" in m && !reglages.redemarrage.includes("verifComptes") ? ["verifComptes"] : [];
        for (const c of Object.keys(m)) if (c in reglages.valeurs) reglages.valeurs[c] = m[c];
        if ("logo" in m) reglages.logo = m.logo ? "data:image/png;base64," + m.logo : null;
        reglages.redemarrage = enMarche ? ("verifComptes" in m ? redemarrage : reglages.redemarrage) : [];
        actions.reglages();
        poster({ type: "reglagesChanges", erreur: null, enMarche, redemarrage });
      });
    },
    // Onglet Sauvegardes : comme --apercu (générations du cloud, une sauvegarde de ce PC).
    sauvegardes() {
      const t = maintenant(), qui = ["Kenzo92", "Lea481", "Kenzo92", "Lea481"];
      const liste = [0, 1, 2, 3, 4].map((i) => ({ id: "g:" + (131 - i), date: t - i * 900000, par: qui[i % 4], cloud: true, pc: i === 0, actuelle: i === 0 }));
      liste.push({ id: "p:conflit-1", date: t - 30 * 3600000, par: "Kenzo92", cloud: false, pc: true, actuelle: false, sorte: "conflit" });
      poster({ type: "sauvegardes", serveur: actuel && actuel.id, erreur: null, taillePc: 812e6, liste });
    },
    reparer(m) {
      reparation = true;
      envoyerEtat();
      plusTard(900, () => {
        const h = maintenant() - 26 * 3600000, fait = manques === "exact" || !!m.texte, recul = manques === "recul";
        reparation = false;
        if (fait) manques = null;
        envoyerEtat();
        poster({ type: "reparation", erreur: null, fait, impossible: manques === "impossible" ? "Il manque level.dat, le cœur du monde, et il n'en reste aucune copie." : null,
          aConfirmer: recul && !fait, accord: recul ? "essai" : null, occupe: manques === "occupe" ? "Tom" : null, dernierHote: recul || manques === "impossible" ? "Tom" : null,
          bilan: { exacts: 2, monde: null, reculs: recul ? [{ sorte: "zone", dimension: "overworld", x: -512, z: 1024, date: h }, { sorte: "joueur", nom: "Alex", date: h }] : [],
            perdus: recul ? [{ sorte: "zone", dimension: "the_nether", x: 0, z: 0 }, { sorte: "creatures", dimension: "overworld", x: 512, z: 0 }, { sorte: "fichier", nom: "plugins/Exemple.jar" }] : [] } });
      });
    },
    reparerCloud() { plusTard(900, () => { cloudPerdu = null; manques = manques || "exact"; envoyerEtat(); poster({ type: "cloudRepare", erreur: null }); }); },
    revenir(m) { journal("[Appli] Aperçu : retour à la sauvegarde " + m.id + " (rien n'est envoyé)."); poster({ type: "retour", erreur: null }); },
    // Même filtre que OuvrirLien (Cloudex.cs) : un lien refusé là-bas se voit ici dans la console.
    lien(m) {
      const permis = /^https:\/\/([a-z0-9-]+\.)?exemple\.fr(\/[a-z0-9-]*)?(#joueur\/[A-Za-z0-9_.~%-]{1,120})?$/;
      if (permis.test(m.url || "")) window.open(m.url, "_blank");
      else console.warn("[hôte factice] lien refusé par le filtre de l'appli : " + m.url);
    },
    stockage() {
      plusTard(500, cloudflareSto);
      plusTard(900, () => posterSto({ serveurs: sto === "ancien" ? null : { jours: joursSto, choix: [3, 7, 14, 30, 90], serveurs: placeSto() } }));
      plusTard(700, () => posterSto({ pc: { disque: "C:", total: 953e9, libre: 442e9, mondes: 21e9, sauvegardes: 18.3e9, cache: cacheSto } }));
    },
    site(m) {
      if (m.faire === "infos") { infosSite(); return; }
      const moi = ++suiteSite, etape = (ms, f) => plusTard(ms, () => { if (moi === suiteSite) f(); });
      const fini = (s) => { siteChoisi = s; envoyerEtat(); posterSite({ pret: s || ORIGINE }); infosSite(); };
      if (m.faire === "arreter") infosSite();
      else if (m.faire === "retirer") etape(600, () => fini(null));
      else if (m.faire === "reconnecter") { posterSite({ attend: "navigateur" }); etape(1500, () => { siteExpire = false; if (m.puis === "retirer") fini(null); else infosSite(); }); }
      else if (m.faire === "mettre") {
        const s = m.nom + "." + m.domaine;
        posterSite({ attend: "travail" });
        if (casSite === "pris") etape(500, () => posterSite({ erreur: "quelque chose utilise déjà " + s + ". Choisis un autre nom" }));
        else etape(500, () => { posterSite({ attend: "certificat" }); etape(params.has("lent") ? 60000 : 1500, () => fini(s)); });
      }
    },
    stockageJours(m) {
      plusTard(900, () => {
        if (sto === "refus") { posterSto({ erreurServeurs: "le cloud ne répond pas" }); return; }
        joursSto = m.jours;
        posterSto({ serveurs: { jours: joursSto, choix: [3, 7, 14, 30, 90], serveurs: placeSto() } });
        cloudflareSto();
      });
    },
    stockageReconnecter() { plusTard(700, () => { stoExpire = false; actions.stockage(); }); },
    viderCache() { plusTard(500, () => { cacheSto = 0; posterSto({ pc: { disque: "C:", total: 953e9, libre: 443.2e9, mondes: 21e9, sauvegardes: 18.3e9, cache: 0 } }); }); },
    // Mon compte : comme cloudex-mcp (/compte/synchro, /compte/couper). ?compte=neuf : aucun agent relié.
    // ?compte=erreur : le compte ne s'ouvre pas tant qu'aucune phrase n'a été tapée. Couper « Mon agent » échoue.
    compte() { plusTard(300, () => poster(params.get("compte") === "erreur" && !phraseTapee ? { type: "compte", erreur: "Impossible de joindre Cloudex : délai dépassé." } : vueCompte())); },
    compteCouper(m) {
      plusTard(400, () => {
        if (m.agent === "a2") { poster({ type: "compte", erreur: "Impossible de joindre Cloudex : délai dépassé." }); return; }
        agentsCompte = agentsCompte.filter((a) => a.id !== m.agent); poster(vueCompte());
      });
    },
    compteUtiliser(m) {
      plusTard(500, () => {
        const mots = String(m.texte).trim().toLowerCase().split(/[^\p{L}]+/u).filter(Boolean);
        if (mots.includes("faux")) poster({ type: "compte", erreurPhrase: "Cette phrase n’ouvre aucun compte." });
        else { phraseCompte = mots.join(" "); phraseTapee = true; poster(Object.assign(vueCompte(), { phraseChangee: true })); }
      });
    },
    // Installation guidée (Installation.cs) : chaque attente se lève 1,5 s après « ouvrir la page ».
    installer() {
      const moi = ++suiteInstall, vue = (m) => poster(Object.assign({ type: "installation", attend: null, erreur: null, fini: false, mail: "kenzo@exemple.fr", site: null, serveurs: 0, comptes: null }, m));
      const etape = (ms, f) => plusTard(ms, () => { if (moi === suiteInstall) f(); });
      const attendre = (m, suite) => { vue(m); pageInstall = () => { pageInstall = null; etape(1500, suite); }; };
      const embuche = (nom) => { const i = embuches.indexOf(nom); if (i >= 0) embuches.splice(i, 1); return i >= 0; };
      const fin = () => {
        neuf = false; guidee = true;
        const revenus = embuches.includes("retrouvee") ? serveurs.length : 0;
        vue({ etape: "site", fini: true, site: "cloudex-web.cloudex-7f3k2p.workers.dev", serveurs: revenus });
        envoyerEtat();
        if (revenus) plusTard(1500, () => { vide = false; actuel = serveurs[0]; envoyerEtat(); });
      };
      const site = () => { vue({ etape: "site" }); etape(700, fin); };
      const cloud = () => {
        vue({ etape: "cloud" });
        etape(700, () => embuche("erreur") ? vue({ etape: "cloud", erreur: "Cloudflare ne répond pas. Vérifie ta connexion à Internet." })
          : embuche("mail") ? attendre({ etape: "cloud", attend: "mail" }, site) : site());
      };
      const stockage = () => { vue({ etape: "stockage" }); etape(700, () => embuche("carte") ? attendre({ etape: "stockage", attend: "carte" }, cloud) : cloud()); };
      const comptes = () => embuche("comptes") ? attendre({ etape: "compte", attend: "compte", comptes: [{ id: "c1", nom: "Mon compte" }, { id: "c2", nom: "Le club de jeux" }] }, stockage) : stockage();
      vue({ etape: "compte", attend: "navigateur", mail: null });
      pageInstall = () => {};
      etape(params.has("lent") ? 60000 : 1500, comptes);
    },
    premierAnnuler() {},
    premierServeur() { plusTard(600, () => poster({ type: "ecran", nom: "creationIci" })); },   // comme quand le site ne répond pas
    installerAnnuler() { suiteInstall++; pageInstall = null; },
    installerPage() { if (pageInstall) pageInstall(); },
    installerCompte() { if (pageInstall) pageInstall(); },
    installerInscription() { console.log("[hôte factice] page d'inscription de Cloudflare"); },
    copier(m) { if (navigator.clipboard && m.texte) navigator.clipboard.writeText(m.texte).catch(() => {}); },
  };

  const CLAUDE = { couleur: "#D97757", d: "m4.7144 15.9555 4.7174-2.6471.079-.2307-.079-.1275h-.2307l-.7893-.0486-2.6956-.0729-2.3375-.0971-2.2646-.1214-.5707-.1215-.5343-.7042.0546-.3522.4797-.3218.686.0608 1.5179.1032 2.2767.1578 1.6514.0972 2.4468.255h.3886l.0546-.1579-.1336-.0971-.1032-.0972L6.973 9.8356l-2.55-1.6879-1.3356-.9714-.7225-.4918-.3643-.4614-.1578-1.0078.6557-.7225.8803.0607.2246.0607.8925.686 1.9064 1.4754 2.4893 1.8336.3643.3035.1457-.1032.0182-.0728-.164-.2733-1.3539-2.4467-1.445-2.4893-.6435-1.032-.17-.6194c-.0607-.2547-.1032-.4675-.1032-.7286L6.287.1335 6.6997 0l.9957.1336.419.3642.6192 1.4147 1.0018 2.2282 1.5543 3.0296.4553.8985.2429.8318.091.255h.1579v-.1457l.1275-1.706.2368-2.0947.2307-2.6956.0789-.7589.3764-.9107.7468-.4918.5828.2793.4797.686-.0668.4433-.2853 1.8517-.5586 2.9021-.3643 1.9429h.2125l.2429-.2429.9835-1.3053 1.6514-2.0643.7286-.8196.85-.9046.5464-.4311h1.0321l.759 1.1293-.34 1.1657-1.0625 1.3478-.8804 1.1414-1.2628 1.7-.7893 1.36.0729.1093.1882-.0183 2.8535-.6071 1.5421-.2793 1.8396-.3157.8318.3886.091.3946-.3278.8075-1.967.4857-2.3072.4614-3.4364.8136-.0425.0304.0486.0607 1.5482.1457.6618.0364h1.6211l3.0175.2247.7893.522.4736.6376-.079.4857-1.2142.6193-1.6393-.3886-3.825-.9107-1.3113-.3279h-.1822v.1093l1.0929 1.0686 2.0035 1.8092 2.5075 2.3314.1275.5768-.3218.4554-.34-.0486-2.2039-1.6575-.85-.7468-1.9246-1.621h-.1275v.17l.4432.6496 2.3436 3.5214.1214 1.0807-.17.3521-.6071.2125-.6679-.1214-1.3721-1.9246L14.38 17.959l-1.1414-1.9428-.1397.079-.674 7.2552-.3156.3703-.7286.2793-.6071-.4614-.3218-.7468.3218-1.4753.3886-1.9246.3157-1.53.2853-1.9004.17-.6314-.0121-.0425-.1397.0182-1.4328 1.9672-2.1796 2.9446-1.7243 1.8456-.4128.164-.7164-.3704.0667-.6618.4008-.5889 2.386-3.0357 1.4389-1.882.929-1.0868-.0062-.1579h-.0546l-6.3385 4.1164-1.1293.1457-.4857-.4554.0608-.7467.2307-.2429 1.9064-1.3114Z" };
  let phraseCompte = "lampe tigre océan biscuit", phraseTapee = false;
  let agentsCompte = params.get("compte") === "neuf" ? [] : [
    { id: "a1", nom: "Claude", domaine: "claude.ai", logo: CLAUDE, relie: maintenant() - 40 * 60000, vu: maintenant() - 5 * 60000, serveurs: 4 },
    { id: "a2", nom: "Mon agent", domaine: "agent.exemple.net", logo: null, relie: maintenant() - 3 * 86400000, vu: maintenant() - 86400000, serveurs: 2 },
  ];
  const vueCompte = () => ({ type: "compte", phrase: phraseCompte, mcp: "https://cloudex-mcp.exemple.workers.dev/mcp", agents: agentsCompte,
    exemples: [Object.assign({ nom: "Claude" }, CLAUDE)].map((a) => ({ nom: a.nom, logo: { couleur: a.couleur, d: a.d } })),
    serveurs: serveurs.map((s) => ({ id: s.id, nom: s.nom, jeu: s.jeu })) });

  // Pour les bancs (app/src/tests/banc-interface.mjs) : renvoyer l'état, ou poster un message à la page.
  window.hoteFactice = { poster, envoyerEtat, mode };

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

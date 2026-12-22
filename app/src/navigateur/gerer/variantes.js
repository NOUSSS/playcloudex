// Prototype « feuille Gérer » (21/12/2026) : /?gerer=1&e=autre habille la vraie interface.
// Commun : plus d'onglet « Qui peut entrer » (tout le monde entre, robots refusés). Sauvegardes : plus
// d'en-tête de trois lignes. Réglages : rangés par groupes, plus de phrase « X héberge » au milieu.
(() => {
  const V = "B";   // 21/12 : sauvegardes façon A, réglages en cartes (B), catégories refaites
  const $ = (id) => document.getElementById(id);
  const svg = {
    actualiser: '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 11a8 8 0 1 0-2.3 5.7"/><path d="M20 4v7h-7"/></g></svg>',
    cadenas: '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/></g></svg>',
    nuage: '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" d="M7 18h10.5a4 4 0 0 0 .6-7.95A6 6 0 0 0 6.4 9.1 4.5 4.5 0 0 0 7 18Z"/></svg>',
    pc: '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round"><rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20h8M12 16v4"/></g></svg>',
    cle: '<svg viewBox="0 0 14 22" aria-hidden="true"><use href="#porte-cle"/></svg>',
    monde: '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2"><circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c2.5 2.6 3.7 5.6 3.7 9s-1.2 6.4-3.7 9c-2.5-2.6-3.7-5.6-3.7-9S9.5 5.6 12 3Z"/></g></svg>',
    dossier: '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" d="M3 6.5A1.5 1.5 0 0 1 4.5 5H9l2 2.5h8.5A1.5 1.5 0 0 1 21 9v9.5a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 18.5Z"/></svg>',
  };
  const tete = (nom) => '<img class="pg-tete" alt="" src="https://mc-heads.net/avatar/' + encodeURIComponent(nom) + '/16">';
  const MC = window.MC;
  let maxi = "20", vu = null, brute = "", redessiner = () => {}, resuivre = () => {};   // écouté dès maintenant : les réglages arrivent avant la fin du chargement
  window.chrome.webview.addEventListener("message", (ev) => { if (ev.data.type === "etat") { vu = ev.data; setTimeout(() => { redessiner(); resuivre(); }); } if (ev.data.type === "reglages") { brute = ev.data.description || ""; redessiner(); } });
  const css = `
    #ongletAcces { display: none !important; }
    .vue-sauv > .jr-haut, #reglagesNote { display: none !important; }
    .pg-icone { width: 36px; height: 36px; padding: 0; display: inline-grid; place-items: center; }
    .pg-icone svg { width: 18px; height: 18px; }
    .pg-tete { width: 16px; height: 16px; image-rendering: pixelated; border-radius: 2px; flex: none; }
    .pg-verrou { display: inline-flex; align-items: center; gap: 8px; color: var(--texte-2); font-size: var(--t1); font-weight: 400; }
    .pg-verrou svg { width: 14px; height: 14px; flex: none; }
    .sv-ligne .bouton:disabled svg { width: 14px; height: 14px; margin-right: 6px; vertical-align: -2px; }
    .pg-groupe { margin-top: 28px; }
    .pg-groupe:first-child { margin-top: 0; }
    .pg-groupe-tete { display: flex; align-items: center; gap: 10px; min-height: 28px; padding-bottom: 8px; color: var(--texte-2); font-size: var(--t2); font-weight: 500; }
    .pg-groupe-tete > img, .pg-groupe-tete > svg { width: 18px; height: 18px; flex: none; image-rendering: pixelated; }
    .pg-groupe-tete .pg-verrou { margin-left: auto; }
    .pg-groupe .acces { border-top: 2px solid var(--filet); }
    .pg-groupe .acces:last-child { border-bottom: 2px solid var(--filet); }
    #vueReglages .rangs { border: 0; }
    #vueReglages .rangs > * { border-top: 0; }
    .pg-danger { margin-top: 28px; }
    .pg-danger:not(:has(.acces:not([hidden]))) { display: none; }
    .feuille-tete #svActualiser { gap: 8px; }
    .feuille-tete #svActualiser svg { width: 16px; height: 16px; }
    .pg-groupe-tete svg use { fill: currentColor; }
    .pg-tuiles .pg-icone { height: auto; }
    .pg-jour .pg-verrou { margin-left: auto; margin-right: 12px; }
    .pg-jour .pg-verrou + .pg-icone { margin-left: 0; }
    /* B : cartes */
    .pgB .pg-groupe { background: var(--tableau); border: 2px solid var(--filet) !important; border-radius: 8px; padding: 12px 16px 4px; }
    .pgB .pg-groupe .acces:last-child { border-bottom: 0; }
    .pgB .pg-groupe-tete { padding-bottom: 4px; }
    .pgB .pg-groupe { margin-top: 16px; }
    /* C : aperçu de la liste des serveurs de Minecraft */
    .pg-apercu { display: grid; grid-template-columns: 64px minmax(0, 1fr) auto; gap: 4px 14px; align-items: start; padding: 14px; background: #000; border: 2px solid #6f6f6f; border-radius: 2px; font-family: ui-monospace, Consolas, monospace; }
    .pg-apercu .logo-serveur { width: 64px; height: 64px; grid-row: span 2; }
    .pg-apercu b { color: #fff; font-weight: 400; font-size: 15px; }
    .pg-apercu span.desc { color: #aaa; font-size: 14px; }
    .pg-apercu .barres { display: inline-flex; gap: 2px; align-items: flex-end; height: 16px; }
    .pg-apercu .barres i { width: 3px; background: #3c3; } 
    .pg-apercu-boutons { display: flex; flex-wrap: wrap; gap: 8px; margin: 12px 0 4px; }
    .pg-apercu-boutons .coche { margin-left: auto; }
    /* sauvegardes */
    .pg-barre { display: flex; align-items: center; gap: 10px; min-height: 40px; margin-bottom: 12px; color: var(--texte-2); }
    .pg-barre .pg-icone { margin-left: auto; }
    .pg-tuiles { display: grid; grid-template-columns: 1fr 1fr auto; gap: 12px; align-items: stretch; margin-bottom: 20px; }
    .pg-tuile { display: flex; flex-direction: column; gap: 4px; padding: 12px 14px; background: var(--tableau); border: 2px solid var(--filet); border-radius: 8px; }
    .pg-tuile small { display: inline-flex; align-items: center; gap: 6px; color: var(--texte-2); font-size: var(--t1); }
    .pg-tuile small svg { width: 14px; height: 14px; }
    .pg-tuile b { font-weight: 500; font-size: var(--t3); display: inline-flex; align-items: center; gap: 8px; }
    .pg-tuile b .qui { font-size: var(--t2); color: var(--texte-2); display: inline-flex; gap: 6px; align-items: center; }
    .pg-jour { display: flex; align-items: center; }
    .pg-jour .pg-icone { margin-left: auto; width: 32px; height: 32px; }
    @media (max-width: 760px) { .pg-tuiles { grid-template-columns: 1fr 1fr; } .pg-tuiles .pg-icone { grid-column: 1 / -1; justify-self: end; } .pg-apercu-boutons .coche { margin-left: 0; flex-basis: 100%; } }
    /* Réglages repartis de zéro */
    .rg { display: flex; flex-direction: column; gap: 16px; }
    .rg-mc { display: flex; flex-direction: column; gap: 12px; }
    /* La ligne sélectionnée de l'écran Multijoueur (client officiel 26.3) : fond noir, cadre blanc
       égal des quatre côtés, 305 × 36 pixels du jeu, 2 pixels d'écran par pixel du jeu. */
    .rg-mc-rang { display: flex; flex-wrap: wrap; gap: 12px; }
    .rg-mc-ligne { position: relative; box-sizing: border-box; flex: 0 1 610px; min-width: 0; height: 72px; background: #000; border: 2px solid #fff; }
    .rg-mc-ligne img { position: absolute; left: 2px; top: 2px; width: 64px; height: 64px; display: block; }
    .rg-mc-toile { position: absolute; left: 2px; top: -6px; image-rendering: pixelated; }
    .rg-mc-boutons2 { flex: 1 1 120px; display: flex; flex-direction: column; justify-content: space-between; gap: 8px; }
    .rg-mc-boutons2 .bouton { min-height: 32px; height: 32px; padding-block: 0; justify-content: center; }
    .rg-mc-modal { margin: 0 0 12px; }
    .dialog:has(.rg-mc-modal) { width: min(660px, calc(100vw - 32px)); max-width: none; }   /* 610 px : la description coupe au même mot que dans le jeu */
    .rg-mc-duo { display: flex; gap: 8px; }
    .rg-mc-duo #btnLogo { flex: 1; }
    .rg-mc-duo #btnRetirerLogo { width: 32px; padding: 0; flex: none; }
    .rg .bouton { gap: 8px; }
    .rg .bouton svg { width: 16px; height: 16px; flex: none; }
    .rg-tuiles { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 16px; }
    .rg-tuile { display: flex; flex-direction: column; gap: 10px; padding: 16px; background: var(--tableau); border: 2px solid var(--filet); border-radius: 8px; }
    .rg-large { grid-column: 1 / -1; }
    .rg-tuile h4 { margin: 0; font-size: var(--t1); font-weight: 500; color: var(--texte-2); }
    .rg-tuile p { margin: 0; font-size: var(--t1); line-height: 16px; color: var(--texte-2); }
    .rg-tuile p:empty { display: none; }
    .rg-code { display: flex; align-items: center; gap: 12px; }
    .rg-code code { font-size: 18px; letter-spacing: .04em; color: var(--texte); }
    .rg-code .bouton { margin-left: auto; }
    .rg-inter { display: inline-flex; align-items: center; gap: 12px; cursor: pointer; }
    .rg-inter input { position: absolute; opacity: 0; width: 1px; height: 1px; }
    .rg-glissiere { position: relative; width: 40px; height: 22px; flex: none; border-radius: 11px; background: var(--bord); transition: background .15s; }
    .rg-glissiere::after { content: ""; position: absolute; top: 3px; left: 3px; width: 16px; height: 16px; border-radius: 50%; background: var(--texte); transition: transform .15s; }
    .rg-inter input:checked ~ .rg-glissiere { background: var(--cle); }
    .rg-inter input:checked ~ .rg-glissiere::after { transform: translateX(18px); }
    .rg-inter input:disabled ~ * { opacity: .55; cursor: default; }
    .rg-inter input:focus-visible ~ .rg-glissiere { outline: 2px solid var(--cle); outline-offset: 2px; }
    .rg-plugins { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px 16px; }
    .rg-plugin { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .rg-plugin img, .rg-cloudex { width: 32px; height: 32px; flex: none; border-radius: 6px; }
    .rg-cloudex { display: grid; place-items: center; background: var(--mur); color: var(--cle); }
    .rg-cloudex svg { width: 12px; height: 19px; fill: currentColor; }
    .rg-plugin span { display: flex; flex-direction: column; min-width: 0; }
    .rg-plugin b { font-weight: 500; }
    .rg-plugin small { font-size: var(--t1); color: var(--texte-2); }
    .rg-maj { margin-left: 8px; padding: 1px 6px; border-radius: 4px; background: color-mix(in srgb, var(--cle) 18%, transparent); color: var(--cle); font-style: normal; font-size: 12px; font-weight: 400; }
    /* Partie : les réglages du jeu, changés en marche */
    .rg-choix, .rg-bascules { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 14px 16px; }
    .rg-bascules { margin-top: 6px; }
    .rg-choix label { display: grid; grid-template-columns: 24px minmax(0, 1fr); gap: 6px 10px; align-items: center; }
    .rg-choix label > span:last-child { grid-column: 1 / -1; position: relative; }
    .rg-choix select { width: 100%; }
    .rg-image { width: 24px; height: 24px; image-rendering: pixelated; object-fit: contain; }
    .rg-bascules .rg-inter { min-height: 32px; gap: 10px; }
    .rg-bascules .rg-glissiere { margin-left: auto; }
    .rg-tete { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    .rg-tete .rg-plus-tard { font-weight: 400; }
    .rg-plus-tard { display: inline-flex; align-items: center; gap: 6px; font-size: var(--t1); color: var(--texte-2); }
    .rg-plus-tard svg { width: 14px; height: 14px; }
    .rg-plus-tard.oui { color: var(--cle); }
    .rg-etats { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-bottom: 16px; padding: 8px 10px; border: 2px dashed var(--filet); border-radius: 8px; color: var(--texte-2); font-size: var(--t1); }
    .rg-etats { gap: 6px 6px; } .rg-facons { display: inline-flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-left: 10px; }
    .rg-etats button[aria-pressed="true"] { background: var(--texte); color: var(--mur); border-color: var(--texte); }
    /* Barre des changements pas encore enregistrés, comme sur Discord : rien ne part avant « Enregistrer ». */
    .rg-barre { position: absolute; left: 50%; bottom: 20px; z-index: 5; width: min(760px, calc(100% - 32px)); box-sizing: border-box; display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 10px 16px; align-items: center;
      padding: 12px 12px 12px 16px; background: var(--choisi); border: 2px solid var(--bord); border-radius: 8px; box-shadow: 0 12px 32px rgba(0, 0, 0, .5); transform: translate(-50%, 0); transition: transform .18s ease-out, opacity .18s, background .15s; }
    .rg-barre.cachee { transform: translate(-50%, calc(100% + 32px)); opacity: 0; visibility: hidden; transition: transform .18s ease-in, opacity .18s, visibility 0s .18s; }
    .rg-barre-titre { font-size: var(--t2); }
    .rg-barre-boutons { display: flex; gap: 8px; }
    .rg-puces { grid-column: 1 / -1; order: -1; display: flex; flex-wrap: wrap; gap: 8px; max-height: 116px; overflow-y: auto; }
    .rg-puce { display: inline-flex; align-items: center; gap: 8px; min-height: 32px; padding: 0 4px 0 8px; background: var(--mur); border-radius: 6px; font-size: var(--t1); max-width: 100%; box-sizing: border-box; }
    .rg-puce > img { width: 18px; height: 18px; image-rendering: pixelated; object-fit: contain; flex: none; }
    .rg-puce > svg { width: 16px; height: 16px; flex: none; }
    .rg-puce s { color: var(--texte-2); text-decoration: none; }
    .rg-puce .rg-va { width: 12px; height: 12px; color: var(--texte-2); }
    .rg-puce .rg-val { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .rg-puce button { display: grid; place-items: center; width: 24px; height: 24px; padding: 0; background: none; border: 0; border-radius: 4px; color: var(--texte-2); cursor: pointer; }
    .rg-puce button:hover { color: var(--texte); background: var(--choisi); }
    .rg-puce button svg { width: 12px; height: 12px; }
    .rg-relance { display: inline-flex; align-items: center; gap: 5px; color: var(--cle); }
    .rg-relance svg { width: 14px; height: 14px; }
    .rg-alerte { background: #5b2320; border-color: #f2716b; animation: rg-secoue .35s; }
    @keyframes rg-secoue { 20%, 60% { transform: translate(calc(-50% - 7px), 0); } 40%, 80% { transform: translate(calc(-50% + 7px), 0); } }
    .feuille:has(.rg-barre:not(.cachee)) .feuille-corps { padding-bottom: 170px; }
    @media (max-width: 760px) { .rg-barre { grid-template-columns: minmax(0, 1fr); bottom: 12px; } .rg-barre-boutons > * { flex: 1; justify-content: center; } }
    @media (prefers-reduced-motion: reduce) { .rg-barre, .rg-alerte { transition: none; animation: none; } }
    .rg-plugins > .bouton { grid-column: 1 / -1; justify-self: start; }
    .rg-monde { display: flex; align-items: center; flex-wrap: wrap; gap: 12px; }
    .rg-monde-date { flex: 1 1 260px; margin: 0; color: var(--texte-2); }
    .rg-fin { display: flex; justify-content: flex-end; }
    .rg-suppr { background: none !important; border-color: transparent !important; color: var(--erreur, #f2716b) !important; }
    .rg-suppr:hover { text-decoration: underline; }
    @media (max-width: 760px) { .rg-choix label { grid-template-columns: 24px minmax(0, 1fr) 150px; } .rg-choix label > span:last-child { grid-column: auto; } .rg-tuiles { grid-template-columns: minmax(0, 1fr); } .rg-mc-ligne { flex-basis: 100%; } .rg-mc-boutons2 { flex-direction: row; flex-basis: 100%; } .rg-mc-boutons2 > * { flex: 1; } .rg-code code { font-size: 16px; } }
  `;
  addEventListener("DOMContentLoaded", () => {
    document.head.append(Object.assign(document.createElement("style"), { textContent: css }));
    document.body.classList.add("pg" + V);
    const rangs = document.querySelector("#vueReglages .rangs");
    const rCode = $("rangCode"), rPlugins = $("rangPlugins");
    const rFichiers = [...rangs.children].find((n) => n.textContent.includes("Dossier du serveur"));
    // ---------- Réglages (repartis de zéro, 21/12 20 h 45) ----------
    // Plus de lignes : la fiche du serveur telle qu'on la voit dans Minecraft en haut, puis des tuiles.
    // Le pseudo part dans Mon compte (lu dans le launcher), « Supprimer » devient un lien discret.
    const vueR = $("vueReglages");
    const ancien = vueR.querySelector(".rangs");
    ancien.hidden = true;
    const fiche = document.createElement("div");
    fiche.className = "rg";
    fiche.innerHTML = `
      <div class="rg-mc">
        <div class="rg-mc-rang"><div class="rg-mc-ligne"><img alt=""><canvas class="rg-mc-toile" role="img"></canvas></div><span class="rg-mc-boutons2"></span></div>
      </div>
      <div class="rg-tuiles">
        <section class="rg-tuile"><h4>Code d’accès</h4><div class="rg-code"></div></section>
        <section class="rg-tuile"><h4 class="rg-tete">Comptes Minecraft</h4><div class="rg-comptes"></div></section>
        <section class="rg-tuile rg-large"><h4>Partie</h4><div class="rg-choix"></div><div class="rg-bascules"></div></section>
        <section class="rg-tuile rg-large"><h4>Plugins</h4><div class="rg-plugins"></div></section>
        <section class="rg-tuile rg-large"><h4>Monde sur ce PC</h4><div class="rg-monde"></div></section>
      </div>
      <div class="rg-fin"></div>`;
    vueR.append(fiche);
    const q = (s) => fiche.querySelector(s);
    const crayon = '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" d="M4 20h4L19 9l-4-4L4 16Z"/></svg>';
    $("btnLogo").innerHTML = crayon + "<span>Logo</span>";
    $("btnDescription").innerHTML = crayon + "<span>Description</span>";
    $("btnRetirerLogo").innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13"/></svg>';
    $("btnRetirerLogo").title = "Retirer le logo"; $("btnRetirerLogo").setAttribute("aria-label", "Retirer le logo");
    const duo = document.createElement("span"); duo.className = "rg-mc-duo"; duo.append($("btnLogo"), $("btnRetirerLogo"));
    q(".rg-mc-boutons2").append(duo, $("btnDescription"));
    // Comptes : un interrupteur à la place de la case.
    const coche = $("verifComptes");
    const inter = document.createElement("label");
    inter.className = "rg-inter";
    inter.append(coche, Object.assign(document.createElement("span"), { className: "rg-glissiere" }), Object.assign(document.createElement("span"), { textContent: "Vérifier les comptes" }));
    q(".rg-comptes").append(inter);
    const RELANCE = svg.actualiser;
    const plusTard = Object.assign(document.createElement("span"), { className: "rg-plus-tard", innerHTML: RELANCE + "Redémarrage nécessaire", hidden: true });
    q(".rg-tete").append(plusTard);
    // Partie : ce que la création règle, changé ensuite en marche (essayé sur un vrai Paper 26.3).
    const dire = (t) => { const n = $("toast"); n.textContent = t; n.classList.add("show"); clearTimeout(dire.m); dire.m = setTimeout(() => n.classList.remove("show"), 2600); };
    // Chaque réglage : son nom, son image, sa ligne, comment le lire, le remettre et l'écrire en clair.
    const suivis = [];
    let compter = () => {};
    const CHOIX = [["difficulte", "Difficulté", ["Paisible", "Facile", "Normale", "Difficile"], 2], ["mode", "Mode de jeu", ["Survie", "Créatif", "Aventure", "Spectateur"], 0],
      ["nuit", "Pour passer la nuit", ["Tous dorment", "La moitié dort", "Un seul dort"], 0], ["joueurs", "Joueurs maximum", ["5", "10", "20", "30", "50"], 2],
      ["vue", "Distance de vue", ["6 chunks", "8 chunks", "10 chunks", "12 chunks", "16 chunks"], 2], ["simulation", "Distance de simulation", ["4 chunks", "6 chunks", "8 chunks", "10 chunks"], 2]];
    const BASCULES = [["pvp", "PvP", 1], ["inventaire", "Garder l’inventaire", 0], ["monstres", "Monstres", 1], ["phantoms", "Phantoms", 1], ["nether", "Portails du Nether", 1], ["commandes", "Blocs de commande", 0]];
    for (const [cle, nom, valeurs, defaut] of CHOIX) {
      const l = document.createElement("label");
      l.innerHTML = '<img class="rg-image" alt="" src="' + MC.partie[cle] + '"><span>' + nom + '</span><span><select class="champ">' + valeurs.map((v, i) => "<option" + (i === defaut ? " selected" : "") + ">" + v + "</option>").join("") + "</select></span>";
      l.querySelector("select").addEventListener("change", () => compter());
      const champ = l.querySelector("select");
      suivis.push({ nom, image: '<img alt="" src="' + MC.partie[cle] + '">', ligne: l, lire: () => champ.value, mettre: (v) => { champ.value = v; }, dire: (v) => v });
      q(".rg-choix").append(l);
    }
    for (const [cle, nom, actif] of BASCULES) {
      const l = document.createElement("label"); l.className = "rg-inter";
      l.innerHTML = '<img class="rg-image" alt="" src="' + MC.partie[cle] + '"><input type="checkbox"' + (actif ? " checked" : "") + '><span>' + nom + '</span><span class="rg-glissiere"></span>';
      const champ = l.querySelector("input");
      champ.addEventListener("change", () => compter());
      suivis.push({ nom, image: '<img alt="" src="' + MC.partie[cle] + '">', ligne: l, lire: () => champ.checked, mettre: (v) => { champ.checked = v; }, dire: (v) => v ? "Oui" : "Non" });
      q(".rg-bascules").append(l);
    }
    const copier = rCode.querySelector("[data-copie]");
    copier.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round"><rect x="8" y="8" width="12" height="12" rx="2"/><path d="M16 8V5.5A1.5 1.5 0 0 0 14.5 4h-9A1.5 1.5 0 0 0 4 5.5v9A1.5 1.5 0 0 0 5.5 16H8"/></g></svg><span>Copier</span>';
    q(".rg-code").append($("codeAcces"), copier);
    // Plugins : tous ceux du serveur, avec leur logo ; « à jour au prochain démarrage » sur ceux en retard.
    const PLUGINS = [["Geyser", "Joueurs Bedrock (téléphone, console)"], ["Floodgate", "Bedrock sans compte Java"], ["ViaVersion", "Autres versions de Java"], ["ViaBackwards", "Versions plus anciennes"], ["Chunky", "Prépare la carte d’avance"], ["SkinsRestorer", "Skins sans compte Minecraft"], ["MCXboxBroadcast", "Rejoindre depuis une console"]];
    const L = window.LOGOS_PLUGINS || {};
    q(".rg-plugins").innerHTML = PLUGINS.map(([n, d]) => '<div class="rg-plugin" data-nom="' + n + '" title="' + d + '"><img alt="" src="' + (L[n] || "") + '"><span><b>' + n + '<i class="rg-maj" hidden>nouvelle version</i></b><small>' + d + '</small></span></div>').join("")
      + '<div class="rg-plugin" title="Repères, inventaires et fermes de Cloudex"><span class="rg-cloudex">' + svg.cle + '</span><span><b>Cloudex</b><small>Repères, inventaires, fermes</small></span></div>';
    q(".rg-plugins").append($("btnMajPlugins"));
    const plusTardPlugins = Object.assign(document.createElement("span"), { className: "rg-plus-tard oui", innerHTML: svg.actualiser + "Mise à jour au prochain démarrage", hidden: true });
    plusTardPlugins.style.gridColumn = "1 / -1";
    q(".rg-plugins").append(plusTardPlugins);
    $("btnMajPlugins").textContent = "Mettre à jour maintenant";
    // Monde : la copie de ce PC, ou rien si ce PC n'a jamais hébergé.
    const ouvrir = rFichiers.querySelector(".boutons .bouton");
    ouvrir.innerHTML = svg.dossier + "<span>Ouvrir le dossier</span>";
    q(".rg-monde").innerHTML = '<p class="rg-monde-date"></p>';
    q(".rg-monde").append(ouvrir);
    // Supprimer, en bas, discret.
    const suppr = $("btnSupprimer");
    if (suppr) { suppr.classList.add("rg-suppr"); q(".rg-fin").append(suppr); }
    // Texte et barres dessinés comme dans le jeu : nom en blanc, joueurs et description en gris.
    const image = (src) => new Promise((ok) => { const i = new Image(); i.onload = () => ok(i); i.src = src; });
    const glyphes = new Map([[" ", { avance: 4 }]]);
    let barres = null, eteint = null;
    // Description telle qu'écrite dans server.properties : couleurs du jeu (§6…), gras (§l), deux lignes.
    const COULEURS = { 0: "#000000", 1: "#0000aa", 2: "#00aa00", 3: "#00aaaa", 4: "#aa0000", 5: "#aa00aa", 6: "#ffaa00", 7: "#aaaaaa", 8: "#555555", 9: "#5555ff", a: "#55ff55", b: "#55ffff", c: "#ff5555", d: "#ff55ff", e: "#ffff55", f: "#ffffff" };
    const pret = Promise.all(MC.police.map(async (p) => {
      const img = await image(p.img), lignes = p.chars.map((l) => [...l]), cw = img.width / lignes[0].length, ch = img.height / lignes.length;
      const c = document.createElement("canvas"); c.width = img.width; c.height = img.height;
      const g = c.getContext("2d"); g.drawImage(img, 0, 0);
      const px = g.getImageData(0, 0, c.width, c.height).data;
      lignes.forEach((l, ly) => l.forEach((car, lx) => {
        if (car === "\u0000" || car === " " || glyphes.has(car)) return;
        let w = 0;
        for (let x = cw - 1; x >= 0 && !w; x--) for (let y = 0; y < ch; y++) if (px[((ly * ch + y) * c.width + lx * cw + x) * 4 + 3]) { w = x + 1; break; }
        glyphes.set(car, { img, sx: lx * cw, sy: ly * ch, w, h: ch, haut: p.ascent, avance: w + 1 });
      }));
    })).then(async () => { barres = await image(MC.ping); eteint = await image(MC.injoignable); });
    const signe = (car) => glyphes.get(car) || glyphes.get(car === "’" ? "'" : "?");
    const largeurMc = (t) => [...t].reduce((n, car) => n + signe(car).avance, 0);
    // Mêmes positions que le jeu, relevées sur le client officiel : logo 32, texte à 35, description à
    // 12 et 21, barres à 15 du bord. Éteint (sans relais depuis le 22/12), le jeu ne joint personne.
    const ETEINT = "\u0001Impossible de se connecter au serveur";
    function dessinerLigne(ligneMc, texte, allume) {
      const nom = document.getElementById("nomServeur").textContent, toile = ligneMc.querySelector("canvas"), L = Math.floor((ligneMc.clientWidth - 4) / 2);
      if (!eteint || L < 40) return;
      const logo = $("logoImage"), src = !logo.hidden && logo.src ? logo.src : MC.inconnu, vignette = ligneMc.querySelector("img");
      if (vignette.src !== src) vignette.src = src;
      toile.setAttribute("aria-label", nom + ", " + texte.replace(/§.|\u0001/g, ""));
      toile.width = L; toile.height = 40; toile.style.width = L * 2 + "px"; toile.style.height = "80px";
      const g = toile.getContext("2d"); g.translate(0, 4);   // l'accent des majuscules dépasse en haut
      const passe = (car, x, y, couleur) => {
        const s = signe(car); if (!s.img) return;
        const c = document.createElement("canvas"); c.width = s.w; c.height = s.h;
        const k = c.getContext("2d"); k.drawImage(s.img, s.sx, s.sy, s.w, s.h, 0, 0, s.w, s.h);
        k.globalCompositeOperation = "source-in"; k.fillStyle = couleur; k.fillRect(0, 0, s.w, s.h);
        g.drawImage(c, x, y + 7 - s.haut);
      };
      const ombre = (c) => "#" + [1, 3, 5].map((i) => (parseInt(c.slice(i, i + 2), 16) >> 2).toString(16).padStart(2, "0")).join("");
      // Une suite de [caractère, couleur, gras], ombre d'abord, un pixel plus bas à droite.
      const ecrire = (suite, x, y) => {
        for (const d of [1, 0]) { let cx = x; for (const [car, c, gras] of suite) { passe(car, cx + d, y + d, d ? ombre(c) : c); if (gras) passe(car, cx + d + 1, y + d, d ? ombre(c) : c); cx += signe(car).avance + (gras ? 1 : 0); } }
      };
      const uni = (t, c) => [...t].map((car) => [car, c, false]), large = (suite) => suite.reduce((n, [car, , gras]) => n + signe(car).avance + (gras ? 1 : 0), 0);
      const n = document.getElementById("statJoueurs").textContent.match(/(\d+) \/ (\d+)/) || [0, "0"];
      const droite = allume ? [...uni(n[1], "#aaaaaa"), ...uni("/", "#555555"), ...uni(maxi, "#aaaaaa")] : [];
      g.drawImage(allume ? barres : eteint, L - 15, 0);
      ecrire(droite, L - 20 - large(droite), 1);
      let titre = nom;
      while (titre && largeurMc(titre) > L - 35 - 25 - large(droite)) titre = titre.slice(0, -1);
      ecrire(uni(titre, "#ffffff"), 35, 1);
      const lignes = [];
      let c = "#808080", gras = false;
      for (const para of texte.split(/\n|\\n/)) {
        let ligne = [], mot = [];
        const poser = () => { if (ligne.length && large(ligne) + large(mot) > L - 37) { lignes.push(ligne); ligne = []; } ligne.push(...mot); mot = []; };
        for (let i = 0; i < para.length; i++) {
          if (para[i] === "\u0001") { c = "#ff0000"; continue; }   // rouge vif, hors des couleurs §
          if (para[i] === "§") { const k = (para[++i] || "").toLowerCase(); if (COULEURS[k]) { c = COULEURS[k]; gras = false; } else if (k === "l") gras = true; else if (k === "r") { c = "#808080"; gras = false; } continue; }
          mot.push([para[i], c, gras]);
          if (para[i] === " ") poser();
        }
        poser(); lignes.push(ligne);
      }
      lignes.slice(0, 2).forEach((l, i) => ecrire(l, 35, 12 + i * 9));
    }
    const dessinerListe = () => { const allume = etatAppli() !== "libre"; dessinerLigne(q(".rg-mc-ligne"), allume ? brute : ETEINT, allume); };
    const etatAppli = () => (vu && vu.mode !== "libre" ? "allume" : "libre");
    // Serveur allumé, ici ou chez un pote : les réglages restent ouverts (la vraie page les grise encore).
    const ouvrirReglages = () => { if (etatAppli() !== "libre") for (const id of ["verifComptes", "btnLogo", "btnRetirerLogo", "btnDescription"]) if ($(id).disabled && !$(id).classList.contains("charge")) $(id).disabled = false; };
    for (const id of ["verifComptes", "btnLogo", "btnRetirerLogo", "btnDescription"]) new MutationObserver(ouvrirReglages).observe($(id), { attributes: true, attributeFilter: ["disabled"] });
    ouvrirReglages();
    // ---------- Annuler / Enregistrer ----------
    // Logo, description et comptes passent par l'hôte factice, qui les prend aussitôt : ici ils ne sont
    // que montrés, « base » garde ce que le serveur a vraiment.
    let recus = null, base = null, envoi = false;
    const attente = new Set();
    const demander = (m) => window.chrome.webview.postMessage(Object.assign({ action: "changerReglages" }, m));
    const vignette = (src) => '<img alt="" src="' + (src || MC.inconnu) + '" style="image-rendering:auto">';
    suivis.push(
      { nom: "Logo", image: "", ligne: $("btnLogo"), lire: () => recus.logo || "", mettre: (v) => demander({ logo: v.split(",")[1] || "" }), dire: vignette },
      { nom: "Description", image: crayon, ligne: $("btnDescription"), lire: () => recus.description, mettre: (v) => demander({ description: v }), dire: (v) => v.replace(/§./g, "").replace(/[&<>]/g, (c) => "&#" + c.charCodeAt(0) + ";") },
      { nom: "Vérifier les comptes", image: "", ligne: q(".rg-comptes .rg-inter"), relance: true, lire: () => !!recus.verifComptes, mettre: (v) => demander({ verifComptes: v }), dire: (v) => v ? "Oui" : "Non" });
    const barre = document.createElement("div"); barre.className = "rg-barre cachee"; barre.setAttribute("role", "region"); barre.setAttribute("aria-label", "Changements pas enregistrés");
    barre.innerHTML = '<div class="rg-puces"></div><span class="rg-barre-titre" role="status"></span><span class="rg-barre-boutons"><button type="button" class="bouton">Annuler</button><button type="button" class="bouton principal">Enregistrer</button></span>';
    $("feuille").append(barre);
    const [bAnnuler, bEnregistrer] = barre.querySelectorAll(".rg-barre-boutons button");
    const croix = '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" d="M5 5l14 14M19 5 5 19"/></svg>';
    const va = '<svg class="rg-va" viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round" d="M4 12h16M14 6l6 6-6 6"/></svg>';
    const changes = () => base ? suivis.filter((r, i) => r.lire() !== base[i]) : [];
    // Façon d'avant, gardée pour comparer : chaque réglage part dès qu'on le touche, un mot en bas le dit.
    let barreVoulue = true;
    const toutDeSuite = () => {
      const liste = changes(), allume = etatAppli() !== "libre";
      if (!liste.length) return;
      base = suivis.map((r) => r.lire());
      if (allume && liste.some((r) => r.relance)) { if (attente.has("comptes")) attente.delete("comptes"); else attente.add("comptes"); }
      setTimeout(() => dire(liste[0].nom + (!allume ? " : enregistré" : liste[0].relance ? " : au prochain démarrage" : " : changé en jeu")), 30);
    };
    compter = () => {
      if (!recus) return;
      if (!base) base = suivis.map((r) => r.lire());
      if (!barreVoulue) toutDeSuite();
      maxi = suivis.find((r) => r.nom === "Joueurs maximum").lire(); redessiner();
      const liste = changes(), allume = etatAppli() !== "libre", tard = allume ? liste.filter((r) => r.relance).length : 0;
      plusTard.hidden = !allume || (!barreVoulue && !attente.has("comptes")); plusTard.classList.toggle("oui", tard > 0); etiqueter();
      if (!envoi) barre.classList.toggle("cachee", !liste.length || $("vueReglages").hidden);
      if (!liste.length) return;
      const n = liste.length, s = n > 1 ? "s" : "";
      barre.querySelector(".rg-barre-titre").innerHTML = n + " changement" + s + " pas enregistré" + s;
      const puces = barre.querySelector(".rg-puces"); puces.textContent = "";
      for (const r of allume ? [...liste].sort((a, b) => !!b.relance - !!a.relance) : liste) {   // ce qui attend un redémarrage d'abord
        const p = document.createElement("span"); p.className = "rg-puce";
        const avant = base[suivis.indexOf(r)];
        p.innerHTML = r.image + "<span>" + r.nom + "</span>" + (r.nom === "Description" ? "" : "<s>" + r.dire(avant) + "</s>") + va + '<span class="rg-val">' + r.dire(r.lire()) + "</span>"
          + (r.relance && allume ? '<span class="rg-relance">' + RELANCE + "redémarrage</span>" : "") + '<button type="button" title="Annuler ce changement" aria-label="Annuler : ' + r.nom + '">' + croix + "</button>";
        p.querySelectorAll("s img, .rg-val img").forEach((i) => { i.style.cssText += ";width:20px;height:20px;display:block"; });
        p.querySelector("button").addEventListener("click", () => { r.mettre(avant); compter(); });
        puces.append(p);
      }
    };
    bAnnuler.addEventListener("click", () => { for (const r of changes()) r.mettre(base[suivis.indexOf(r)]); compter(); });
    // Les comptes gardent leur mise en garde (inventaires, pseudos) : la fenêtre d'aujourd'hui, à l'enregistrement.
    let confirmation = false;
    bEnregistrer.addEventListener("click", () => {
      if (!changes().some((r) => r.relance)) return enregistrer();
      const coche = $("verifComptes");
      confirmation = true; coche.dispatchEvent(new Event("change", { bubbles: true })); confirmation = false;
      coche.checked = !!recus.verifComptes;
      $("modalBoutons").lastElementChild.addEventListener("click", enregistrer);
    });
    const enregistrer = () => {
      const liste = changes(), allume = etatAppli() !== "libre", tard = allume ? liste.filter((r) => r.relance) : [];
      envoi = true; bEnregistrer.classList.add("charge"); bAnnuler.disabled = bEnregistrer.disabled = true;
      setTimeout(() => {
        envoi = false; bEnregistrer.classList.remove("charge"); bAnnuler.disabled = bEnregistrer.disabled = false;
        base = suivis.map((r) => r.lire()); compter();
        if (tard.length) attente.add("comptes");
        dire(!allume ? "Enregistré" : tard.length === liste.length ? "Enregistré, au prochain démarrage du serveur" : tard.length ? "Changé en jeu, les comptes au prochain démarrage" : "Changé en jeu");
        etiqueter();
      }, 900);
    };
    // Après l'enregistrement, l'étiquette dit ce qui attend encore le redémarrage.
    const etiqueter = () => { const a = attente.has("comptes"); plusTard.innerHTML = RELANCE + (a ? "Au prochain démarrage" : "Redémarrage nécessaire"); if (a) plusTard.classList.add("oui"); };
    // Quitter les réglages avec des changements : la barre rougit et tremble, comme sur Discord.
    const retenir = (ev) => {
      if (!changes().length || $("vueReglages").hidden || $("feuille").hidden) return;
      ev.preventDefault(); ev.stopImmediatePropagation();
      barre.classList.remove("rg-alerte"); void barre.offsetWidth; barre.classList.add("rg-alerte");
      clearTimeout(retenir.m); retenir.m = setTimeout(() => barre.classList.remove("rg-alerte"), 1600);
    };
    document.addEventListener("click", (ev) => { if (ev.target.closest("#btnFermerFeuille, .feuille-tete .onglets button")) retenir(ev); }, true);
    document.addEventListener("keydown", (ev) => { if (ev.key === "Escape" && $("modal").hidden) retenir(ev); }, true);
    // Ni fenêtre pour confirmer la case des comptes, ni pour retirer le logo : la barre suffit.
    document.addEventListener("change", (ev) => { if (barreVoulue && !confirmation && ev.target.id === "verifComptes") { ev.stopImmediatePropagation(); demander({ verifComptes: ev.target.checked }); } }, true);
    document.addEventListener("click", (ev) => { if (barreVoulue && ev.target.closest("#btnRetirerLogo")) { ev.stopImmediatePropagation(); demander({ logo: "" }); } }, true);
    $("btnDescription").addEventListener("click", () => { $("modalBoutons").lastElementChild.textContent = barreVoulue ? "Valider" : "Enregistrer"; });
    window.chrome.webview.addEventListener("message", (ev) => {
      if (ev.data.type === "etat") setTimeout(() => { compter(); etiqueter(); });
      if (ev.data.type === "reglages") { recus = ev.data; setTimeout(compter); }
      if (ev.data.type === "reglagesChanges") setTimeout(() => $("toast").classList.remove("show"));
    });
    window.chrome.webview.postMessage({ action: "reglages" });
    redessiner = dessinerListe;
    pret.then(dessinerListe);
    new ResizeObserver(dessinerListe).observe(q(".rg-mc-ligne"));
    // Description : la ligne allumée dans la fenêtre, redessinée pendant la frappe.
    $("btnDescription").addEventListener("click", () => {
      const champ = $("modalChamp"), apercu = document.createElement("div");
      document.querySelectorAll(".rg-mc-modal").forEach((n) => n.remove());
      $("modalTexte").hidden = true;
      apercu.className = "rg-mc-ligne rg-mc-modal"; apercu.innerHTML = '<img alt=""><canvas class="rg-mc-toile" role="img"></canvas>';
      champ.before(apercu);
      const maj = () => dessinerLigne(apercu, champ.value || $("nomServeur").textContent, true);
      champ.addEventListener("input", maj); requestAnimationFrame(maj);
      const fin = new MutationObserver(() => { if ($("modal").hidden) { $("modalTexte").hidden = false; apercu.remove(); champ.removeEventListener("input", maj); fin.disconnect(); } });
      fin.observe($("modal"), { attributes: true, attributeFilter: ["hidden"] });
    });
    const suivre = () => {
      dessinerListe();
      inter.title = $("verifAide").textContent;
      const enRetard = $("pluginsTexte").textContent;
      fiche.querySelectorAll(".rg-plugin").forEach((p) => { const n = p.dataset.nom || ""; const i = p.querySelector(".rg-maj"); if (i) i.hidden = rPlugins.hidden || !n || !enRetard.toLowerCase().includes(n.toLowerCase()); });
      // Un plugin ne se change pas en marche : en retard, il attend le prochain démarrage.
      const allume = etatAppli() !== "libre";
      plusTardPlugins.hidden = rPlugins.hidden || !allume;
      const cache = rPlugins.hidden || allume; if ($("btnMajPlugins").hidden !== cache) $("btnMajPlugins").hidden = cache;
      const date = ($("sauvegarde").textContent.match(/: (.+)$/) || [])[1];
      q(".rg-monde-date").textContent = date ? "Copie du " + date : "Aucune copie : ce PC n’a jamais hébergé";
      ouvrir.hidden = !date;
      suppr && (q(".rg-fin").hidden = $("rangSupprimer").hidden);
    };
    for (const n of [$("descriptionTexte"), $("reglagesNote"), $("verifAide"), $("pluginsTexte"), $("sauvegarde"), $("logoImage"), $("rangPlugins"), $("rangSupprimer")])
      new MutationObserver(suivre).observe(n, { childList: true, characterData: true, subtree: true, attributes: true });
    resuivre = suivre;
    suivre();

    // Boutons du prototype : les trois états du serveur.
    const etats = document.createElement("div"); etats.className = "rg-etats";
    for (const [m, t] of [["libre", "Éteint"], ["autre", "Allumé chez Tom"], ["moi", "Allumé chez moi"]]) {
      const b = Object.assign(document.createElement("button"), { type: "button", className: "bouton petit", textContent: t });
      b.addEventListener("click", () => { attente.clear(); window.prototypeEtat(m); }); b.dataset.m = m; etats.append(b);
    }
    etats.prepend("Serveur :");
    const facons = document.createElement("span"); facons.className = "rg-facons"; facons.append("Façon :");
    for (const [v, t] of [[true, "Annuler / Enregistrer"], [false, "Tout de suite (avant)"]]) {
      const b = Object.assign(document.createElement("button"), { type: "button", className: "bouton petit", textContent: t }); b.dataset.facon = v ? "barre" : "direct";
      b.setAttribute("aria-pressed", v);
      b.addEventListener("click", () => { bAnnuler.click(); setTimeout(() => { barreVoulue = v; for (const x of facons.children) x.setAttribute("aria-pressed", x === b); compter(); }, 50); });
      facons.append(b);
    }
    etats.append(facons);
    $("vueReglages").prepend(etats);
    window.chrome.webview.addEventListener("message", (ev) => { if (ev.data.type === "etat") for (const b of etats.querySelectorAll("[data-m]")) b.setAttribute("aria-pressed", b.dataset.m === ev.data.mode); });
    if (vu) for (const b of etats.querySelectorAll("[data-m]")) b.setAttribute("aria-pressed", b.dataset.m === vu.mode);

    // ---------- Sauvegardes ----------
    const SV = "A";
    const vue = $("vueSauv");
    const btnAct = $("svActualiser");
    btnAct.innerHTML = svg.actualiser + "<span>Actualiser</span>";
    $("btnFermerFeuille").before(btnAct);
    const suivreOnglet = () => { btnAct.hidden = vue.hidden; };
    new MutationObserver(suivreOnglet).observe(vue, { attributes: true, attributeFilter: ["hidden"] }); suivreOnglet();
    const hote = () => { const m = $("svNote").textContent.match(/^(.+?) héberge le serveur/); return m ? m[1] : null; };
    const ici = () => /^Arrête d’abord/.test($("svNote").textContent);
    let haut = null;
    if (SV === "B") {
      haut = document.createElement("div"); haut.className = "pg-barre";
      vue.prepend(haut);
    } else if (SV === "C") {
      haut = document.createElement("div"); haut.className = "pg-tuiles";
      vue.prepend(haut);
    }
    const appliquer = () => {
      const h = hote();
      // Boutons « Revenir ici » grisés : un cadenas et la raison au survol (A et C), la barre en B.
      document.querySelectorAll("#svListe .sv-ligne .bouton").forEach((b) => {
        const raison = h ? h + " héberge : possible quand il aura fini" : ici() ? "Arrête d’abord le serveur" : "";
        b.title = b.disabled ? raison : "";
        if (SV !== "B" && b.disabled && !b.querySelector("svg")) b.insertAdjacentHTML("afterbegin", svg.cadenas);
      });
      if (SV === "A") {
        const j = document.querySelector("#svListe .sv-jour");
        if (j) {
          j.classList.add("pg-jour");
          let v = j.querySelector(".pg-verrou");
          if (!v) { v = document.createElement("span"); v.className = "pg-verrou"; j.append(v); }
          v.hidden = !h;
          if (h) v.innerHTML = svg.cadenas + tete(h) + "<span>" + h + " héberge</span>";
        }
      } else if (SV === "B") {
        haut.innerHTML = h ? tete(h) + "<span>" + h + " héberge : retour possible quand il aura fini</span>" : ici() ? "<span>Arrête d’abord le serveur pour revenir à une sauvegarde</span>" : "";
        haut.append(btnAct);
      } else if (SV === "C") {
        const cloud = $("infoMonde").textContent.match(/: (.+?)(?:, envoyé par (.+))?$/) || [];
        const pc = $("sauvegarde").textContent.match(/: (.+)$/) || [];
        haut.innerHTML = '<div class="pg-tuile"><small>' + svg.nuage + 'Dans le cloud</small><b>' + (cloud[1] || "—") + (cloud[2] ? '<span class="qui">' + tete(cloud[2]) + cloud[2] + "</span>" : "") + '</b></div>'
          + '<div class="pg-tuile"><small>' + svg.pc + 'Sur ce PC</small><b>' + (pc[1] || "—") + "</b></div>";
        haut.append(btnAct);
      }
    };
    new MutationObserver(appliquer).observe($("svListe"), { childList: true });
    new MutationObserver(appliquer).observe($("svNote"), { childList: true, characterData: true, subtree: true });
    appliquer();
  });
})();

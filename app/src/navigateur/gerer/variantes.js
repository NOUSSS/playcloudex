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
    /* L'écran Multijoueur du jeu : terre assombrie, 2 pixels d'écran par pixel du jeu. */
    .rg-mc-liste { padding: 16px; background: linear-gradient(rgba(0, 0, 0, .72), rgba(0, 0, 0, .72)), url("${MC.terre}") 0 0 / 64px 64px; box-shadow: inset 0 8px 8px -4px #000, inset 0 -8px 8px -4px #000; image-rendering: pixelated; }
    .rg-mc-entree { position: relative; height: 64px; }
    .rg-logo { position: absolute; left: 0; top: 0; width: 64px; height: 64px; }
    .rg-logo img { width: 64px; height: 64px; display: block; image-rendering: auto; }
    .rg-mc-toile { position: absolute; left: 0; top: 0; image-rendering: pixelated; }
    .rg-mc-bas { display: flex; align-items: center; flex-wrap: wrap; gap: 8px 12px; }
    .rg-mc-boutons { display: flex; flex-wrap: wrap; gap: 8px; margin-left: auto; }
    .rg-mc-boutons .bouton, .rg .bouton { gap: 8px; }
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
    .rg-inter input:checked + .rg-glissiere { background: var(--cle); }
    .rg-inter input:checked + .rg-glissiere::after { transform: translateX(18px); }
    .rg-inter input:disabled ~ * { opacity: .55; cursor: default; }
    .rg-inter input:focus-visible + .rg-glissiere { outline: 2px solid var(--cle); outline-offset: 2px; }
    .rg-plugins { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 12px 16px; }
    .rg-plugin { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .rg-plugin img, .rg-cloudex { width: 32px; height: 32px; flex: none; border-radius: 6px; }
    .rg-cloudex { display: grid; place-items: center; background: var(--mur); color: var(--cle); }
    .rg-cloudex svg { width: 12px; height: 19px; fill: currentColor; }
    .rg-plugin span { display: flex; flex-direction: column; min-width: 0; }
    .rg-plugin b { font-weight: 500; }
    .rg-plugin small { font-size: var(--t1); color: var(--texte-2); }
    .rg-maj { margin-left: 8px; padding: 1px 6px; border-radius: 4px; background: color-mix(in srgb, var(--cle) 18%, transparent); color: var(--cle); font-style: normal; font-size: 12px; font-weight: 400; }
    .rg-plugins > .bouton { grid-column: 1 / -1; justify-self: start; }
    .rg-monde { display: flex; align-items: center; flex-wrap: wrap; gap: 12px; }
    .rg-monde-date { flex: 1 1 260px; margin: 0; color: var(--texte-2); }
    .rg-fin { display: flex; justify-content: flex-end; }
    .rg-suppr { background: none !important; border-color: transparent !important; color: var(--erreur, #f2716b) !important; }
    .rg-suppr:hover { text-decoration: underline; }
    @media (max-width: 760px) { .rg-tuiles { grid-template-columns: minmax(0, 1fr); } .rg-mc-boutons { margin-left: 0; } .rg-code code { font-size: 16px; } }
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
        <div class="rg-mc-liste"><div class="rg-mc-entree"><span class="rg-logo"></span><canvas class="rg-mc-toile" role="img"></canvas></div></div>
        <div class="rg-mc-bas">
          <span class="rg-verrou pg-verrou"></span>
          <span class="rg-mc-boutons"></span>
        </div>
      </div>
      <div class="rg-tuiles">
        <section class="rg-tuile"><h4>Code d’accès</h4><div class="rg-code"></div></section>
        <section class="rg-tuile"><h4>Comptes Minecraft</h4><div class="rg-comptes"></div></section>
        <section class="rg-tuile rg-large"><h4>Plugins</h4><div class="rg-plugins"></div></section>
        <section class="rg-tuile rg-large"><h4>Monde sur ce PC</h4><div class="rg-monde"></div></section>
      </div>
      <div class="rg-fin"></div>`;
    vueR.append(fiche);
    const q = (s) => fiche.querySelector(s);
    q(".rg-logo").append($("logoImage"));
    const crayon = '<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round" d="M4 20h4L19 9l-4-4L4 16Z"/></svg>';
    $("btnLogo").innerHTML = crayon + "<span>Logo</span>";
    $("btnDescription").innerHTML = crayon + "<span>Description</span>";
    $("btnRetirerLogo").textContent = "Retirer le logo";
    q(".rg-mc-boutons").append($("btnLogo"), $("btnRetirerLogo"), $("btnDescription"));
    // Comptes : un interrupteur à la place de la case.
    const coche = $("verifComptes");
    const inter = document.createElement("label");
    inter.className = "rg-inter";
    inter.append(coche, Object.assign(document.createElement("span"), { className: "rg-glissiere" }), Object.assign(document.createElement("span"), { textContent: "Vérifier les comptes" }));
    q(".rg-comptes").append(inter);
    const copier = rCode.querySelector("[data-copie]");
    copier.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><g fill="none" stroke="currentColor" stroke-width="2.2" stroke-linejoin="round"><rect x="8" y="8" width="12" height="12" rx="2"/><path d="M16 8V5.5A1.5 1.5 0 0 0 14.5 4h-9A1.5 1.5 0 0 0 4 5.5v9A1.5 1.5 0 0 0 5.5 16H8"/></g></svg><span>Copier</span>';
    q(".rg-code").append($("codeAcces"), copier);
    // Plugins : tous ceux du serveur, avec leur logo ; « à jour au prochain démarrage » sur ceux en retard.
    const PLUGINS = [["Geyser", "Joueurs Bedrock (téléphone, console)"], ["Floodgate", "Bedrock sans compte Java"], ["ViaVersion", "Autres versions de Java"], ["ViaBackwards", "Versions plus anciennes"], ["Chunky", "Prépare la carte d’avance"], ["SkinsRestorer", "Skins sans compte Minecraft"], ["MCXboxBroadcast", "Rejoindre depuis une console"]];
    const L = window.LOGOS_PLUGINS || {};
    q(".rg-plugins").innerHTML = PLUGINS.map(([n, d]) => '<div class="rg-plugin" data-nom="' + n + '" title="' + d + '"><img alt="" src="' + (L[n] || "") + '"><span><b>' + n + '<i class="rg-maj" hidden>nouvelle version</i></b><small>' + d + '</small></span></div>').join("")
      + '<div class="rg-plugin" title="Repères, inventaires et fermes de Cloudex"><span class="rg-cloudex">' + svg.cle + '</span><span><b>Cloudex</b><small>Repères, inventaires, fermes</small></span></div>';
    q(".rg-plugins").append($("btnMajPlugins"));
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
    let barres = null;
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
    })).then(async () => { barres = await image(MC.ping); });
    const signe = (car) => glyphes.get(car) || glyphes.get(car === "’" ? "'" : "?");
    const largeurMc = (t) => [...t].reduce((n, car) => n + signe(car).avance, 0);
    function dessinerListe() {
      const nom = document.getElementById("nomServeur").textContent, desc = $("descriptionTexte").textContent.replace(/^—$/, "");
      const toile = q(".rg-mc-toile"), L = Math.floor(q(".rg-mc-entree").clientWidth / 2);
      if (!barres || !L) return;
      toile.setAttribute("aria-label", nom + ", " + desc);
      toile.width = L; toile.height = 32; toile.style.width = L * 2 + "px"; toile.style.height = "64px";
      const g = toile.getContext("2d");
      const ecrire = (t, x, y, couleur) => {
        const c = document.createElement("canvas"); c.width = L; c.height = 32;
        const k = c.getContext("2d");
        for (const car of t) { const s = signe(car); if (s.img) k.drawImage(s.img, s.sx, s.sy, s.w, s.h, x, y + 7 - s.haut, s.w, s.h); x += s.avance; }
        k.globalCompositeOperation = "source-in"; k.fillStyle = couleur; k.fillRect(0, 0, L, 32);
        g.drawImage(c, 0, 0);
      };
      const joueurs = (document.getElementById("statJoueurs").textContent.match(/(\d+) \/ (\d+)/) || [0, "0", "20"]).slice(1, 3).join("/");
      g.drawImage(barres, L - 10, 0);
      ecrire(joueurs, L - 12 - largeurMc(joueurs), 1, "#aaaaaa");
      let n = nom;
      while (n && largeurMc(n) > L - 35 - 16 - largeurMc(joueurs)) n = n.slice(0, -1);
      ecrire(n, 35, 1, "#ffffff");
      // Deux lignes de description au plus, coupées entre les mots, comme le jeu.
      const lignes = [""];
      for (const mot of desc.split(" ")) { const essai = lignes[lignes.length - 1] ? lignes[lignes.length - 1] + " " + mot : mot; if (largeurMc(essai) <= L - 34) lignes[lignes.length - 1] = essai; else lignes.push(mot); }
      lignes.slice(0, 2).forEach((t, i) => ecrire(t, 35, 12 + i * 9, "#aaaaaa"));
    }
    pret.then(dessinerListe);
    new ResizeObserver(dessinerListe).observe(q(".rg-mc-entree"));
    const suivre = () => {
      dessinerListe();
      q(".rg-logo").classList.toggle("vide", $("logoImage").hidden);
      inter.title = $("verifAide").textContent;
      const enRetard = $("pluginsTexte").textContent;
      fiche.querySelectorAll(".rg-plugin").forEach((p) => { const n = p.dataset.nom || ""; const i = p.querySelector(".rg-maj"); if (i) i.hidden = rPlugins.hidden || !n || !enRetard.toLowerCase().includes(n.toLowerCase()); });
      $("btnMajPlugins").hidden = rPlugins.hidden || $("btnMajPlugins").disabled;
      const date = ($("sauvegarde").textContent.match(/: (.+)$/) || [])[1];
      q(".rg-monde-date").textContent = date ? "Copie du " + date : "Aucune copie : ce PC n’a jamais hébergé";
      ouvrir.hidden = !date;
      const m = $("reglagesNote").textContent.match(/^(.+?) héberge le serveur/);
      const v = q(".rg-verrou");
      v.hidden = !m;
      if (m) v.innerHTML = svg.cadenas + tete(m[1]) + "<span>" + m[1] + " héberge : lui seul peut changer la fiche</span>";
      suppr && (q(".rg-fin").hidden = $("rangSupprimer").hidden);
    };
    for (const n of [$("descriptionTexte"), $("reglagesNote"), $("verifAide"), $("pluginsTexte"), $("sauvegarde"), $("logoImage"), $("rangPlugins"), $("rangSupprimer")])
      new MutationObserver(suivre).observe(n, { childList: true, characterData: true, subtree: true, attributes: true });
    suivre();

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

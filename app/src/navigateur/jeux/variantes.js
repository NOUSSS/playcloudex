// Prototype « reconnaître le jeu de chaque serveur » (12/12/2026). Chargé par servir.mjs quand
// l'adresse porte ?jeux=A|B|C|D, après l'hôte factice et avant le script de la page : il habille
// la vraie interface (app/ui/index.html) sans la modifier. Rien ici n'est dans l'appli.
//  A « Pastille »        : rail inchangé, une petite vignette du jeu au coin de chaque clé.
//  B « Rangé par jeu »   : rail inchangé, clés regroupées sous la vignette de leur jeu.
//  C « Noms visibles »   : rail large, groupes titrés par jeu, nom et état toujours lisibles.
//  D « Vignette d'abord » : chaque serveur est la vignette de son jeu, la clé en pastille.
// Partout : le nom du jeu à côté du nom du serveur.
(() => {
  const variante = (new URLSearchParams(location.search).get("jeux") || "A").toUpperCase();
  const JEUX = {
    minecraft: { nom: "Minecraft", icone: "#j-herbe" },
    palworld: { nom: "Palworld", icone: "#j-sphere" },
    sotf: { nom: "Sons of the Forest", icone: "#j-foret" },
  };
  const ORDRE = ["minecraft", "palworld", "sotf"];
  const jeuDe = (j) => (JEUX[j] ? j : "minecraft");
  const parNom = new Map();
  let actuel = null;

  // Vignettes : Minecraft dessinée ici (colline d'herbe en pixels), Palworld et Sons of the
  // Forest reprises des dessins de l'appli (#i-sphere du fil Palworld, #i-foret).
  const DEFS = `<svg width="0" height="0" style="position:absolute" aria-hidden="true">
    <linearGradient id="j-ciel-mc" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#7fb6ee"/><stop offset="1" stop-color="#a9d2f5"/></linearGradient>
    <linearGradient id="j-ciel-pal" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#7cc4e8"/><stop offset="1" stop-color="#3d8f6a"/></linearGradient>
    <linearGradient id="j-ciel-foret" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5d6d72"/><stop offset=".8" stop-color="#1a2124"/></linearGradient>
    <linearGradient id="j-brume-foret" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9fb2b8" stop-opacity="0"/><stop offset="1" stop-color="#9fb2b8" stop-opacity=".35"/></linearGradient>
    <symbol id="j-herbe" viewBox="0 0 32 32">
      <rect width="32" height="32" fill="url(#j-ciel-mc)"/>
      <path fill="#6aad3f" d="M16 4 28 10 16 16 4 10Z"/>
      <path fill="#866043" d="M4 10 16 16V29L4 23Z"/>
      <path fill="#6b4c34" d="M16 16 28 10V23L16 29Z"/>
      <path fill="#5d9e3a" d="M4 10 16 16v4L4 14Z"/>
      <path fill="#4b852d" d="M16 16 28 10v4L16 20Z"/>
      <path fill="#5d9e3a" d="M6 14l2 1v2l-2-1ZM11 16.5l2 1v2l-2-1Z"/>
      <path fill="#4b852d" d="M19 17.5l2-1v2l-2 1ZM24 15l2-1v2l-2 1Z"/>
      <path fill="#a07a58" d="M7 19l2 1v2l-2-1ZM12 23.5l2 1v2l-2-1Z"/>
      <path fill="#57402c" d="M20 22.5l2-1v2l-2 1ZM24 19.5l2-1v2l-2 1Z"/>
      <path fill="#7cbf4c" d="M10 9l2-1 2 1-2 1ZM18 7l2-1 2 1-2 1ZM16 11l2-1 2 1-2 1Z"/>
      <path fill="none" stroke="#14191b" stroke-width="1.2" stroke-linejoin="round" d="M16 4 28 10V23L16 29 4 23V10ZM4 10 16 16 28 10M16 16V29"/>
    </symbol>
    <symbol id="j-sphere" viewBox="0 0 32 32">
      <rect width="32" height="32" fill="url(#j-ciel-pal)"/>
      <path fill="#2f6fd6" d="M5 16a11 11 0 0 1 22 0Z"/><path fill="#f2f4f5" d="M5 16a11 11 0 0 0 22 0Z"/>
      <path fill="none" stroke="#14191b" stroke-width="2.5" d="M5.2 16h21.6M16 5a11 11 0 1 1 0 22a11 11 0 1 1 0-22Z"/>
      <circle cx="16" cy="16" r="3.6" fill="#f2f4f5" stroke="#14191b" stroke-width="2.5"/>
    </symbol>
    <symbol id="j-foret" viewBox="0 0 32 32">
      <rect width="32" height="32" fill="url(#j-ciel-foret)"/>
      <path fill="#2b3539" d="M8 9l3 6h-1.2l3 6h-1.6l2.6 5H3.2l2.6-5H4.2l3-6H6ZM17.5 12l2.3 4.6h-1l2.4 4.8h-1.3l2.1 4.6h-9l2.1-4.6h-1.3l2.4-4.8h-1ZM27 8l3 6h-1.2l3 6h-1.6l2.6 6H21.2l2.6-6h-1.6l3-6H24Z"/>
      <rect y="17" width="32" height="10" fill="url(#j-brume-foret)"/>
      <path fill="#050607" d="M13 5l4 6h-1.6l4.2 6h-2.4l4.4 6.6h-7.5V28h-2.2v-4.4H4.4L8.8 17H6.4l4.2-6H9ZM5 13l2.7 4.4h-1l2.7 4.6H5.7V28H4.3v-6H.6l2.7-4.6h-1ZM25.5 11l3.2 5.2h-1.3l3.6 6.2h-4.7V28h-1.6v-5.6H20l3.6-6.2h-1.3ZM0 26.5Q16 24.5 32 26.5V32H0Z"/>
    </symbol></svg>`;

  const CSS = `
  .cote { position: relative; z-index: 30; }   /* le nom au survol ne passe plus sous la page */
  .vign { display: block; flex: none; border-radius: 4px; overflow: hidden; }
  .puce-jeu { display: inline-flex; align-items: center; gap: 6px; height: 24px; padding: 0 8px 0 4px; border: 2px solid var(--bord); border-radius: 4px; font-size: var(--t1); font-weight: 600; line-height: 20px; color: var(--texte-2); white-space: nowrap; }
  .puce-jeu .vign { width: 16px; height: 16px; border-radius: 2px; }
  #cadre[data-vue="scene"] .puce-jeu { order: -1; flex-basis: 100%; justify-content: center; border: 0; height: 20px; padding: 0; font-size: var(--t2); }
  #cadre[data-vue="scene"] .puce-jeu .vign { width: 20px; height: 20px; }
  ` + ({
    A: `
  .srv .badge { position: absolute; right: 7px; bottom: 7px; width: 20px; height: 20px; border-radius: 4px; box-shadow: 0 0 0 2px var(--tableau); }
  .srv[aria-current] .badge { box-shadow: 0 0 0 2px var(--choisi); }
  .srv:hover:not(:disabled) .badge { box-shadow: 0 0 0 2px var(--survol); }
  .srv .cle { transform: translate(-4px, -3px); }`,
    B: `
  .groupe-jeu { width: 28px; height: 28px; margin-top: 4px; border-radius: 6px; overflow: hidden; flex: none; }
  .groupe-jeu .vign { width: 28px; height: 28px; border-radius: 0; }
  .sep-jeu { width: 32px; height: 2px; flex: none; margin: 6px 0 2px; background: var(--filet); }`,
    C: `
  .cadre { grid-template-columns: 232px minmax(0, 1fr); }
  .cote { align-items: stretch; padding: 16px 12px; }
  .liste { align-items: stretch; gap: 2px; overflow-y: auto; }
  .titre-jeu { display: flex; align-items: center; gap: 8px; height: 28px; margin: 12px 4px 2px; font-size: var(--t1); font-weight: 600; color: var(--texte-2); }
  .titre-jeu:first-child { margin-top: 0; }
  .titre-jeu .vign { width: 20px; height: 20px; }
  .srv { width: 100%; height: 52px; display: flex; align-items: center; justify-content: flex-start; gap: 12px; padding: 0 10px; text-align: left; }
  .srv .cle { width: 14px; height: 22px; flex: none; }
  .srv .txt { position: static; transform: none; opacity: 1; padding: 0; background: none; border: 0; box-shadow: none; min-width: 0; pointer-events: none; }
  .srv .txt .nom, .srv .txt .sous { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .srv .nom { font: 600 var(--t2)/18px var(--texte-police, inherit); font-stretch: 100%; color: var(--texte); }
  .srv .point { top: 50%; right: 10px; transform: translateY(-50%); }
  .plus { width: 100%; justify-content: start; display: flex; gap: 12px; padding: 0 12px; height: 44px; font-weight: 600; font-size: var(--t2); }
  .plus svg { margin: 0 2px; }`,
    D: `
  .srv { height: 56px; }
  .srv .vign-srv { width: 40px; height: 40px; border-radius: 8px; box-shadow: 0 0 0 2px var(--c); }
  .srv .pastille-cle { position: absolute; right: 2px; bottom: 0; width: 22px; height: 26px; display: grid; place-items: center; border-radius: 6px; background: var(--tableau); }
  .srv[aria-current] .pastille-cle { background: var(--choisi); }
  .srv:hover:not(:disabled) .pastille-cle { background: var(--survol); }
  .srv .pastille-cle .cle { width: 12px; height: 19px; }`,
  })[variante];

  function vign(jeu, classe) {
    const s = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    s.setAttribute("class", "vign" + (classe ? " " + classe : ""));
    s.setAttribute("viewBox", "0 0 32 32");
    s.setAttribute("aria-hidden", "true");
    s.innerHTML = '<use href="' + JEUX[jeu].icone + '"/>';
    return s;
  }

  // Le rail : la page le reconstruit quand il change ; on l'habille juste après.
  function habillerRail() {
    const zone = document.getElementById("listeServeurs");
    if (!zone || !zone.querySelector("button.srv:not([data-jeu])")) return;
    const boutons = [...zone.querySelectorAll("button.srv")];
    for (const b of boutons) {
      const nom = (b.querySelector(".nom") || {}).textContent;
      const jeu = jeuDe(parNom.get(nom));
      b.dataset.jeu = jeu;
      const cle = b.querySelector("svg.cle");
      if (variante === "A") b.append(vign(jeu, "badge"));
      if (variante === "C") b.setAttribute("aria-label", b.getAttribute("aria-label") + " (" + JEUX[jeu].nom + ")");
      if (variante === "D") {
        b.style.setProperty("--c", cle.style.getPropertyValue("--c"));
        const p = document.createElement("span");
        p.className = "pastille-cle";
        b.insertBefore(p, cle);
        p.append(cle);
        b.insertBefore(vign(jeu, "vign-srv"), p);
        const sous = b.querySelector(".sous");
        if (sous) sous.textContent = JEUX[jeu].nom + " · " + sous.textContent;
      }
    }
    if (variante === "B" || variante === "C") {
      const jeux = ORDRE.filter((j) => boutons.some((b) => b.dataset.jeu === j));
      zone.textContent = "";
      jeux.forEach((j, i) => {
        if (variante === "B") {
          if (i) zone.append(Object.assign(document.createElement("div"), { className: "sep-jeu" }));
          const g = document.createElement("div");
          g.className = "groupe-jeu"; g.title = JEUX[j].nom;
          g.append(vign(j));
          zone.append(g);
        } else {
          const t = document.createElement("div");
          t.className = "titre-jeu";
          t.append(vign(j), JEUX[j].nom);
          zone.append(t);
        }
        boutons.filter((b) => b.dataset.jeu === j).forEach((b) => zone.append(b));
      });
    }
  }

  function habillerEntete() {
    const et = document.querySelector(".etiquettes");
    if (!et || !actuel) return;
    let p = et.querySelector(".puce-jeu");
    if (!p) { p = document.createElement("span"); p.className = "puce-jeu"; et.insertBefore(p, document.getElementById("cleEntete")); }
    const jeu = jeuDe(actuel);
    if (p.dataset.jeu === jeu) return;
    p.dataset.jeu = jeu; p.textContent = "";
    p.append(vign(jeu), JEUX[jeu].nom);
  }

  // Les messages de l'hôte : on note le jeu de chaque serveur, puis on habille après la page.
  const hote = window.chrome.webview;
  const ajouter = hote.addEventListener.bind(hote);
  hote.addEventListener = (type, f) => ajouter(type, (ev) => {
    const d = ev.data || {};
    if (d.serveurs) d.serveurs.forEach((s) => parNom.set(s.nom, s.jeu));
    if (d.serveur) actuel = d.serveur.jeu || "minecraft";
    f(ev);
    habillerRail(); habillerEntete();
  });

  document.addEventListener("DOMContentLoaded", () => {
    document.body.insertAdjacentHTML("afterbegin", DEFS);
    document.head.append(Object.assign(document.createElement("style"), { textContent: CSS }));
    if (variante === "C") {
      const plus = document.getElementById("btnAjouter");
      plus.append(Object.assign(document.createElement("span"), { textContent: "Ajouter un serveur" }));
    }
  });
})();

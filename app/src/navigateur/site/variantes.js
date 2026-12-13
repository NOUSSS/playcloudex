// Prototype « la page du serveur dans l'appli » (13/12/2026). Chargé par servir.mjs quand l'adresse
// porte ?site=A|B|C, après l'hôte factice et avant le script de la page : il habille la vraie
// interface (app/ui/index.html) sans la modifier. La page du site est la vraie (site/serveur.html
// avec ?appli), servie par un relais local du site (SITE ci-dessous) qui la laisse entrer dans un iframe.
//  A « Bascule »       : Serveur / Page en haut à droite ; Page remplace tout l'écran du serveur.
//  B « Page en dessous » : quand ce PC n'héberge pas, la page est l'écran du serveur, sous une bande
//                        (clé, nom, état, bouton) ; quand il héberge, la console reste et Page bascule.
//  C « Feuille »       : « Page du serveur » ouvre la page par-dessus, comme « Gérer », Fermer revient.
// Partout : un clic sur un joueur ouvre sa fiche dans la page, plus dans le navigateur.
(() => {
  const params = new URLSearchParams(location.search);
  const variante = (params.get("site") || "A").toUpperCase();
  const SITE = params.get("origine") || "http://localhost:8138";
  // Serveurs de l'hôte factice → vraies pages du site (prototype seulement).
  const PAGES = { principal: "principal", creatif: "petit-bois", palworld: "lagon-palworld", test: "principal" };

  const css = document.createElement("style");
  css.textContent = `
  #siteVue { display: none; position: relative; min-width: 0; min-height: 0; background: var(--mur); }
  #siteVue iframe { display: block; width: 100%; height: 100%; border: 0; background: var(--mur); }
  .site-barre { position: absolute; top: 15px; right: 16px; z-index: 1; display: flex; align-items: center; gap: 12px; }
  .bascule { display: inline-flex; gap: 4px; }
  .bascule button { height: 32px; padding: 0 12px; border: 2px solid transparent; border-radius: var(--r); background: none; color: var(--texte-2); font: inherit; font-weight: 600; cursor: pointer; }
  .bascule button:hover { color: var(--texte); }
  .bascule button[aria-pressed="true"] { border-color: var(--bord); color: var(--texte); }

  /* A et C : la page prend toute la place à droite du rail. */
  body.site-ouvert #siteVue { display: block; grid-column: 2; grid-row: 1; z-index: 5; }
  body.site-ouvert #app { visibility: hidden; }
  body.site-ouvert .cadre > #app, body.site-ouvert .cadre > #siteVue { grid-column: 2; grid-row: 1; }
  body.var-C.site-ouvert #siteVue { animation: fondu .15s both; }

  /* B, quand ce PC n'héberge pas : bande en haut, page en dessous. */
  body.var-B #cadre[data-vue="scene"] .app { display: grid; overflow: hidden; padding: 0; gap: 0; text-align: left;
    grid-template-columns: auto minmax(0, 1fr) auto auto; grid-template-rows: auto auto auto minmax(0, 1fr);
    grid-template-areas: "cle titre actions outils" "prog prog prog prog" "bandeaux bandeaux bandeaux bandeaux" "site site site site"; align-items: center; }
  body.var-B #cadre[data-vue="scene"] .cle.grande { grid-area: cle; width: 28px; height: 40px; margin: 12px 0 12px 24px; }
  body.var-B #cadre[data-vue="scene"] #logoJeu { display: none; }
  body.var-B #cadre[data-vue="scene"] .titre { grid-area: titre; flex-direction: row; align-items: center; gap: 12px; max-width: none; margin-left: 14px; }
  body.var-B #cadre[data-vue="scene"] .titre .dymo { font-size: 18px; line-height: 24px; }
  body.var-B #cadre[data-vue="scene"] .etat { font-size: var(--t2); line-height: 20px; }
  body.var-B #cadre[data-vue="scene"] .detail { display: none; }
  body.var-B #cadre[data-vue="scene"] .actions { grid-area: actions; margin-right: 12px; }
  body.var-B #cadre[data-vue="scene"] .actions .bouton { height: 36px; padding: 0 16px; font-size: var(--t2); }
  body.var-B #cadre[data-vue="scene"] .outils { grid-area: outils; position: static; margin-right: 16px; }
  body.var-B #cadre[data-vue="scene"] .prog { grid-area: prog; width: auto; margin: 0 24px 12px; }
  body.var-B #cadre[data-vue="scene"] .bandeaux { grid-area: bandeaux; width: auto; margin: 0 24px 12px; display: grid; grid-template-columns: repeat(auto-fill, minmax(380px, 1fr)); gap: 8px; }
  body.var-B #cadre[data-vue="scene"] .bandeaux:empty { display: none; }
  body.var-B #cadre[data-vue="scene"] .bandeaux .alerte { margin: 0; }
  body.var-B #cadre[data-vue="scene"] #secJoueurs, body.var-B #cadre[data-vue="scene"] #secAcces, body.var-B #cadre[data-vue="scene"] #secPalworld { display: none; }
  body.var-B #cadre[data-vue="scene"] #siteDessous { grid-area: site; display: block; width: 100%; height: 100%; border: 0; border-top: 2px solid var(--filet); }
  body.var-B #cadre[data-vue="scene"] #btnPageServeur, body.var-B #cadre[data-vue="scene"] .outils .bascule { display: none; }
  #siteDessous { display: none; }
  `;
  document.head.appendChild(css);

  let serveur = null, ouvert = false;
  const adresse = (hash) => SITE + "/" + (PAGES[serveur] || serveur) + "?appli" + (hash || "");
  const charger = (iframe, hash) => {
    if (!iframe || !serveur) return;
    const url = adresse(hash);
    if (iframe.dataset.url !== url) { iframe.dataset.url = url; iframe.src = url; }
  };

  // La page avertit l'hôte de chaque action : un lien vers le site s'ouvre dans l'appli.
  const envoyer = window.chrome.webview.postMessage.bind(window.chrome.webview);
  window.chrome.webview.postMessage = (m) => {
    if (m && m.action === "lien" && /cloudex\.com/.test(m.url || "")) {
      const hash = (m.url.match(/#.*$/) || [""])[0];
      ouvrir(hash);
      return;
    }
    if (m && m.action === "serveur") serveur = m.id;
    envoyer(m);
  };
  window.chrome.webview.addEventListener("message", (ev) => {
    const d = ev.data || {};
    if (d.type === "etat" && d.serveur && d.serveur.id && d.serveur.id !== serveur) { serveur = d.serveur.id; fermer(); recharger(); }
  });

  function ouvrir(hash) {
    if (variante === "B" && document.getElementById("cadre").dataset.vue === "scene") {
      charger(document.getElementById("siteDessous"), hash);
      return;
    }
    charger(document.querySelector("#siteVue iframe"), hash);
    ouvert = true; document.body.classList.add("site-ouvert"); maj();
  }
  function fermer() { ouvert = false; document.body.classList.remove("site-ouvert"); maj(); }
  function recharger() {
    if (variante === "B") charger(document.getElementById("siteDessous"));
    const i = document.querySelector("#siteVue iframe");
    if (i && ouvert) charger(i);
  }
  function maj() {
    document.querySelectorAll(".bascule button").forEach((b) => b.setAttribute("aria-pressed", String((b.dataset.k === "page") === ouvert)));
    const n = document.getElementById("siteNom"), src = document.getElementById("nomServeur");
    if (n && src) n.textContent = src.textContent;
  }
  const bascule = () => {
    const g = document.createElement("div");
    g.className = "bascule"; g.setAttribute("role", "group"); g.setAttribute("aria-label", "Vue");
    g.innerHTML = '<button data-k="serveur">Serveur</button><button data-k="page">Page</button>';
    g.addEventListener("click", (e) => { const b = e.target.closest("button"); if (b) b.dataset.k === "page" ? ouvrir() : fermer(); });
    return g;
  };

  document.addEventListener("DOMContentLoaded", () => {
    document.body.classList.add("var-" + variante);
    const vue = document.createElement("section");
    vue.id = "siteVue";
    const barre = document.createElement("header");
    barre.className = "site-barre";
    if (variante === "C") {
      const f = document.createElement("button");
      f.className = "bouton petit"; f.textContent = "Fermer"; f.addEventListener("click", fermer);
      barre.appendChild(f);
    } else barre.appendChild(bascule());
    vue.appendChild(barre);
    vue.appendChild(document.createElement("iframe"));
    document.getElementById("cadre").appendChild(vue);

    const lien = document.getElementById("btnPageServeur");
    if (variante === "A" || variante === "B") {
      // La bascule prend la place du lien « Page du serveur ↗ ».
      lien.style.display = "none";
      const b = bascule(); b.classList.add("mc-seul");
      lien.after(b);
    } else {
      lien.querySelector(".fleche") && lien.querySelector(".fleche").remove();
    }
    if (variante === "B") {
      const i = document.createElement("iframe"); i.id = "siteDessous";
      document.getElementById("app").appendChild(i);
    }
    new MutationObserver(maj).observe(document.getElementById("nomServeur"), { childList: true, characterData: true, subtree: true });
    // B : la vue « scène » montre la page d'office.
    new MutationObserver(() => { if (variante === "B") recharger(); }).observe(document.getElementById("cadre"), { attributes: true, attributeFilter: ["data-vue"] });
    maj();
    setTimeout(() => {
      if (!serveur) serveur = params.get("s") || "principal";
      recharger();
      if (params.has("ouvert")) ouvrir(params.get("hash") || "");
    }, 300);
  });
})();

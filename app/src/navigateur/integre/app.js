// Prototype « tout en un » (13/12/2026), côté appli : l'écran du serveur laisse toute la place à la
// page du site (rail compris à gauche), qui porte elle-même les commandes (integre/page.js).
// Chargé par servir.mjs avec ?integre=v1|v2|v3 (&etat=libre|moi|autre&page=<id du site>).
(() => {
  const q = new URLSearchParams(location.search);
  const v = q.get("integre"), e = q.get("etat") || "libre", page = q.get("page") || "principal";
  const css = document.createElement("style");
  css.textContent = "#cadre > .app { display: none !important; } #integre { grid-column: 2; grid-row: 1; width: 100%; height: 100%; border: 0; background: var(--mur); }";
  document.head.appendChild(css);
  document.addEventListener("DOMContentLoaded", () => {
    const i = document.createElement("iframe");
    i.id = "integre";
    i.src = (q.get("origineSite") || "http://localhost:8138") + "/" + page + "?appli=" + v + "&etat=" + e;
    document.getElementById("cadre").appendChild(i);
  });
})();

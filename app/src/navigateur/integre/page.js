// Prototype « tout en un » (13/12/2026) : les commandes de l'appli dans la page du site.
// Injecté dans site/serveur.html par le relais local du site quand l'adresse porte ?appli=v1|v2|v3
// (&etat=libre|moi|autre). L'état est inventé ici ; en vrai, l'appli l'enverrait par postMessage et
// la page lui renverrait chaque clic. Rien de ceci n'est en ligne.
//  v1 « Bannière » : état et boutons dans la bannière, l'adresse dessous ; console en section.
//  v2 « Poste à droite » : une carte « poste » en tête de la colonne de droite, qui reste visible.
//  v3 « Barre » : état et boutons dans la barre du haut ; console ancrée en bas de la fenêtre.
(() => {
  const q = new URLSearchParams(location.search);
  const v = q.get("appli");
  if (!/^v[123]$/.test(v)) return;
  let etat = q.get("etat") || "libre";
  const $ = (id) => document.getElementById(id);
  const h = (html) => { const t = document.createElement("template"); t.innerHTML = html.trim(); return t.content.firstChild; };

  const css = document.createElement("style");
  css.textContent = `
  .dans-appli .haut-dedans { padding-right: var(--marge) !important; }
  .ap-actions { display: flex; align-items: center; gap: 8px; flex: none; }
  .ap-gerer { display: inline-flex; align-items: center; gap: 6px; }
  .ap-gerer svg { width: 16px; height: 16px; }
  .ap-etat { display: flex; align-items: center; gap: 8px; font-weight: 600; color: var(--texte); white-space: nowrap; }
  .ap-etat .pt { width: 10px; height: 10px; border-radius: 50%; background: var(--texte-3); flex: none; }
  .ap-etat[data-e="moi"] .pt { background: var(--cle-vert); }
  .ap-etat[data-e="autre"] .pt { background: var(--cle); }
  .ap-etat small { color: var(--texte-2); font-weight: 500; font-size: 13px; }
  .ap-demandes { display: flex; flex-wrap: wrap; gap: 12px; margin-bottom: 20px; }
  .ap-demandes .ap-demande { flex: 0 1 560px; }
  .ap-demande { display: flex; align-items: center; gap: 12px; padding: 12px 14px; background: var(--tableau); border: 2px solid var(--cle); border-radius: 8px; }
  .ap-demande img { width: 32px; height: 32px; image-rendering: pixelated; border-radius: 2px; }
  .ap-demande p { flex: 1; font-weight: 500; }
  .ap-demande b { font-weight: 700; }
  .ap-demande .bouton { height: 32px; padding: 0 12px; }
  .ap-console { background: #161412; border: 2px solid var(--filet); border-radius: 8px; display: grid; grid-template-rows: minmax(0, 1fr) auto; }
  .ap-log { padding: 12px 14px; font: 500 13px/20px ui-monospace, "Cascadia Mono", Consolas, monospace; color: var(--texte-2); overflow: auto; white-space: pre-wrap; }
  .ap-log .moi { color: var(--cle); }
  .ap-cmd { display: flex; gap: 8px; padding: 10px; border-top: 2px solid var(--filet); }
  .ap-cmd input { flex: 1; height: 36px; padding: 0 12px; background: var(--puits); border: 2px solid var(--bord); border-radius: 4px; color: var(--texte); font: 500 13px ui-monospace, Consolas, monospace; }
  .ap-cmd input:focus { outline: none; border-color: var(--cle); }

  /* v1 : la bannière porte l'état et les boutons ; l'adresse passe en dessous, à droite. */
  .v1 .banniere-dedans { align-items: flex-end; }
  .v1 .ap-bloc { margin-left: auto; display: grid; justify-items: end; gap: 12px; flex: none; }
  .v1 .ap-bloc .rejoindre { max-width: none; margin: 4px 0 0; grid-auto-flow: column; align-items: center; }
  .v1 .ap-bloc .bouton { height: 40px; }
  .v1 .ap-bloc .bouton.principal { padding: 0 20px; font-size: 15px; }
  .v1 .rejoindre { margin-left: 0; }
  .v1 #apConsoleSec { margin-top: 28px; }
  .v1 #apConsoleSec .ap-console { height: 300px; }

  /* v2 : carte « poste » en tête de la colonne de droite, collée en haut au défilement. */
  .v2 .colonne-droite { position: sticky; top: 84px; }
  .v2 .ap-poste { margin-bottom: 24px; padding: 18px; background: var(--tableau); border: 2px solid var(--cle); border-radius: 8px; display: grid; gap: 14px; }
  .v2 .ap-poste .ap-etat { font-size: 17px; }
  .v2 .ap-poste .ap-actions { flex-wrap: wrap; }
  .v2 .ap-poste .ap-actions .bouton.principal { flex: 1; height: 44px; font-size: 15px; }
  .v2 .ap-poste .ap-console { height: 220px; }
  .v2 .ap-poste .ap-demandes { margin: 0; }
  .v2 .ap-poste .ap-demande { flex: 1 1 100%; flex-wrap: wrap; border-color: var(--filet); padding: 10px 12px; }
  .v2 .ap-poste .ap-demande p { flex: 1 1 calc(100% - 44px); }
  .v2 .ap-poste .ap-demande .bouton { flex: 1; }
  .v2 .ap-poste .ap-demande p { font-size: 13px; }

  /* v3 : la barre du haut est celle de l'appli ; la console est ancrée en bas. */
  .v3 .haut .dymo { opacity: 1 !important; pointer-events: auto !important; flex: none; max-width: none; font-size: 16px; line-height: 22px; }
  .v3 .onglets a { padding: 6px 10px; }
  .v3 .haut .ap-etat small { display: none; }
  .v3 .haut .ap-gerer { width: 36px; padding: 0; font-size: 0; gap: 0; }
  .v3 .haut-dedans { max-width: none; }
  .v3 .onglets { margin-left: 24px !important; margin-right: auto; }
  .v3 .ap-dock { position: fixed; left: 0; right: 0; bottom: 0; z-index: 6; background: var(--puits); border-top: 2px solid var(--filet); }
  .v3 .ap-dock-tete { display: flex; align-items: center; gap: 12px; height: 40px; padding: 0 var(--marge); font-weight: 600; color: var(--texte-2); cursor: pointer; }
  .v3 .ap-dock-tete .vide { flex: 1; }
  .v3 .ap-dock .ap-console { height: 220px; border: 0; border-radius: 0; border-top: 2px solid var(--filet); }
  .v3 .ap-dock[data-ferme] .ap-console { display: none; }
  .v3.ap-moi main { padding-bottom: 300px; }
  `;
  document.head.appendChild(css);

  const ROUAGE = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h10M18 7h2M4 17h4M12 17h8" stroke="currentColor" stroke-width="2" stroke-linecap="round"/><circle cx="16" cy="7" r="2.2" fill="none" stroke="currentColor" stroke-width="2"/><circle cx="10" cy="17" r="2.2" fill="none" stroke="currentColor" stroke-width="2"/></svg>';
  const LOG = [
    "[13:02:11 INFO]: Done (6.412s)! For help, type \"help\"",
    "[13:02:12 INFO]: [Geyser-Spigot] Started Geyser on UDP port 19203",
    "[13:04:40 INFO]: Kenzo92 joined the game",
    "[13:06:02 INFO]: lucas889 joined the game",
    "[13:07:15 INFO]: &lt;lucas889&gt; on va au Nether ?",
    "<span class=moi>&gt; say salut tout le monde</span>",
  ].join("\n");

  const texteEtat = () => etat === "moi" ? ["En ligne chez toi", "depuis 1 h 12 · 2 joueurs"]
    : etat === "autre" ? ["Chez Tom", "2 joueurs · depuis 40 min"] : ["Personne n’héberge", "la clé est libre"];
  const etatHtml = () => { const [a, b] = texteEtat(); return `<p class="ap-etat" data-e="${etat}"><span class="pt"></span>${a} <small>${b}</small></p>`; };
  const actions = () => {
    const g = `<button class="bouton ap-gerer" data-a="gerer">${ROUAGE}Gérer</button>`;
    if (etat === "moi") return `<div class="ap-actions">${g}<button class="bouton" data-a="passer">Passer la main</button><button class="bouton principal" data-a="arreter">Arrêter</button></div>`;
    if (etat === "autre") return `<div class="ap-actions">${g}<button class="bouton principal" data-a="prendre">Prendre la main</button></div>`;
    return `<div class="ap-actions">${g}<button class="bouton principal" data-a="heberger">Héberger chez moi</button></div>`;
  };
  const demandes = () => `<div class="ap-demandes">
      <div class="ap-demande"><img src="https://mc-heads.net/avatar/Kevin_92/32" alt=""><p><b>Kevin_92</b> demande à entrer. Tu le connais ?</p><button class="bouton">Refuser</button><button class="bouton principal">Accepter</button></div>
    </div>`;
  const console_ = () => `<div class="ap-console"><div class="ap-log">${LOG}</div><form class="ap-cmd" onsubmit="return false"><input placeholder="say salut, op Pseudo, whitelist add Pseudo…"><button class="bouton">Envoyer</button></form></div>`;

  function dessiner() {
    const r = $("rejoindre");
    if (v === "v1" && r.closest("[data-ap]")) $("banniere").querySelector(".banniere-dedans").appendChild(r);
    document.querySelectorAll("[data-ap]").forEach((n) => n.remove());
    document.documentElement.classList.toggle("ap-moi", etat === "moi");
    const [qui, sousQui, enl] = etat === "moi" ? ["Kenzo92", "chez toi, depuis 1 h 12", "2"] : etat === "autre" ? ["Tom", "depuis 40 min", "2"] : ["Libre", "dernier hôte : Kenzo92", "0"];
    const tuiles_ = () => { if ($("etat").textContent !== qui) { $("etat").textContent = qui; $("etatSous").textContent = sousQui; $("enLigne").textContent = enl; } };
    tuiles_(); clearInterval(window.apTuiles); window.apTuiles = setInterval(tuiles_, 200);
    const banniere = $("banniere"), tuiles = document.querySelector(".tuiles");
    if (v === "v1") {
      const bloc = h(`<div class="ap-bloc" data-ap>${etatHtml()}${actions()}</div>`);
      banniere.querySelector(".banniere-dedans").appendChild(bloc);
      bloc.appendChild($("rejoindre"));
      tuiles.before(h(`<div data-ap>${demandes()}</div>`));
      if (etat === "moi") tuiles.after(h(`<section id="apConsoleSec" data-ap><div class="titre"><h2>Console</h2></div>${console_()}</section>`));
    } else if (v === "v2") {
      const carte = h(`<section class="ap-poste" data-ap>${etatHtml()}${actions()}${etat === "moi" ? console_() : ""}${demandes()}</section>`);
      document.querySelector(".colonne-droite").prepend(carte);
    } else {
      const haut = document.querySelector(".haut-dedans");
      haut.appendChild(h(`<div style="display:flex;align-items:center;gap:16px" data-ap>${etatHtml()}${actions()}</div>`));
      tuiles.before(h(`<div data-ap>${demandes()}</div>`));
      if (etat === "moi") {
        const dock = h(`<div class="ap-dock" data-ap><div class="ap-dock-tete">Console<span class="vide"></span>2 joueurs · say, op, whitelist…</div>${console_()}</div>`);
        dock.querySelector(".ap-dock-tete").addEventListener("click", () => dock.toggleAttribute("data-ferme"));
        document.body.appendChild(dock);
      }
    }
    document.querySelectorAll("[data-a]").forEach((b) => b.addEventListener("click", () => {
      const a = b.dataset.a;
      etat = a === "heberger" || a === "prendre" ? "moi" : a === "arreter" || a === "passer" ? "libre" : etat;
      if (a !== "gerer") dessiner();
    }));
  }
  document.addEventListener("DOMContentLoaded", () => {
    document.documentElement.classList.add(v);
    // Laisser la page dessiner son état d'abord.
    setTimeout(dessiner, 50);
  });
})();

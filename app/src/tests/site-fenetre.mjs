// Faux site pour l'essai de la fenêtre Cloudex, sur ce PC seulement. node site-fenetre.mjs <port>, puis Cloudex.exe --site-essai=<port>.
// /essai/vus : ce que la page a vu ; /essai/regler?fenetre=non&prete=non : site qui refuse, ou muet.
import http from "node:http";
let fenetre = true, prete = true; const vus = [];
const page = () => `<!doctype html><meta charset=utf-8><title>Essai</title><style>body{background:#0e0f11;color:#eceef1;font:16px Segoe UI;margin:0;display:grid;grid-template-columns:220px 1fr;height:100vh}nav{background:#15171a;padding:24px}main{padding:32px}a{color:#8ab4f8}</style>
<nav>Serveur<br><br>Console</nav><main><h1>Essai du site dans la fenêtre</h1><p id=ou></p><p id=vu></p></main>
<script>ou.textContent=location.href; const f=!!(window.chrome&&chrome.webview); vu.textContent=f?"Dans la fenêtre Cloudex":"Dans un navigateur";
fetch("/essai/vu?fenetre="+f+"&page="+encodeURIComponent(location.pathname+location.hash)); if(f&&${prete})chrome.webview.postMessage({fenetre:"prete"});
fetch("https://appli.survie/index.html",{mode:"no-cors"}).then(()=>fetch("/essai/vu?fichiers=lisibles")).catch(()=>fetch("/essai/vu?fichiers=fermes"))</script>`;
http.createServer((q, r) => {
  const u = new URL(q.url, "http://x"), json = (o) => { r.setHeader("content-type", "application/json"); r.end(JSON.stringify(o)); };
  if (u.pathname === "/essai/vu") { vus.push(new Date().toLocaleTimeString("fr-FR") + " " + decodeURIComponent(u.search)); return json({}); }
  if (u.pathname === "/essai/vus") return json(vus);
  if (u.pathname === "/essai/regler") { for (const [k, v] of u.searchParams) k === "fenetre" ? fenetre = v === "oui" : prete = v === "oui"; return json({ fenetre, prete }); }
  if (u.pathname === "/api/fenetre") return json({ fenetre });
  r.setHeader("content-type", "text/html"); r.end(page());
}).listen(Number(process.argv[2]), "127.0.0.1");

// Banc des détections faites sur la console du serveur Minecraft : les expressions, lues dans le C#, sont
// essayées sur des lignes du serveur et sur des lignes que les joueurs peuvent faire écrire.
// Usage : node banc-console.mjs <dépôt> [<fichier de lignes réelles>]
import { readFileSync, existsSync } from "node:fs";
const depot = process.argv[2];
const sources = readFileSync(depot + "/app/src/Cloudex.cs", "utf8") + "\n" + readFileSync(depot + "/app/src/Consoles.cs", "utf8");
const lire = (nom) => {
  const m = new RegExp("static readonly Regex " + nom + ' = new Regex\\(@"((?:[^"]|"")*)"\\)').exec(sources);
  return m ? new RegExp(m[1].replace(/""/g, '"')) : null;
};
const enTete = lire("EnTete");
// Avant le correctif il n'y a pas d'en-tête retiré : les expressions cherchent dans toute la ligne.
const corps = (ligne) => { if (!enTete) return ligne; const m = enTete.exec(ligne); return m ? ligne.slice(m[0].length) : null; };
const detecte = (nom, ligne) => { const r = lire(nom), c = corps(ligne); return !!(r && c !== null && r.test(c)); };

const H = "[18:05:40 INFO]: ";
// [expression, doit être détectée ?, ligne]
const cas = [
  // Lignes écrites par le serveur.
  ["Rejoint", true, H + "Kenzo92 joined the game"],
  ["Rejoint", true, H + ".lucas889 joined the game"],
  ["Rejoint", true, H + ".Борис遊戲 joined the game"],
  ["Quitte", true, H + "System chat: .lucas889 left the game"],
  ["Rejoint", true, H + "System chat: Kenzo92 joined the game"],
  ["Rejoint", true, "[18:05:40] [Server thread/INFO]: Kenzo92 joined the game"],
  ["Quitte", true, H + "Kenzo92 left the game"],
  ["Pret", true, H + 'Done (12.345s)! For help, type "help"'],
  ["Sauvegardee", true, H + "Saved the game"],
  ["AdresseWarden", true, H + "[Geyser-Spigot] Players can join at https://lagon.wdn.gg (instance 1234)"],
  ["CodeConnexion", true, H + "[Geyser-Spigot] [mcxboxbroadcast] To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code ABCD1234 to authenticate."],
  ["Connecte", true, H + "[Geyser-Spigot] [mcxboxbroadcast] Successfully authenticated as ServeurTest (2535400000000000) with 3/1000 friends"],
  ["CodeAMasquer", true, H + "[une étiquette imprévue] To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code ABCD1234 to authenticate."],
  ["Invisible", true, H + "[Geyser-Spigot] [mcxboxbroadcast] [Primary Session] The privacy setting 'Others can see if you're online' is set to 'Only Me' for Lagon, friends will not see the session in their friends list"],
  ["AgeAVerifier", true, H + "[Geyser-Spigot] [mcxboxbroadcast] [Primary Session] Authentication failed due to the account requiring age verification. Please login to xbox.com"],
  // Lignes que les joueurs font écrire : rien ne doit être détecté.
  ["Invisible", false, H + "<Bob> The privacy setting 'Others can see if you're online' is set to 'Only Me'"],
  ["AgeAVerifier", false, H + "[Not Secure] <Bob> Authentication failed due to the account requiring age verification"],
  ["Rejoint", false, H + "<Борис> joined the game"],
  ["Rejoint", false, H + "<Bob> INFO]: Notch joined the game"],
  ["Rejoint", false, H + "[Not Secure] <Bob> INFO]: Notch joined the game"],
  ["Rejoint", false, H + "<Bob> joined the game"],
  ["Rejoint", false, H + "* Bob INFO]: @a joined the game"],
  ["Rejoint", false, H + "Bob issued server command: /me INFO]: @a joined the game"],
  ["Rejoint", false, H + "@a joined the game"],
  ["Quitte", false, H + "<Bob> INFO]: Kenzo92 left the game"],
  ["Sauvegardee", false, H + "<Bob> Saved the game"],
  ["Sauvegardee", false, H + "[Not Secure] <Bob> Saved the game"],
  ["Sauvegardee", false, H + "Bob issued server command: /me Saved the game"],
  ["Pret", false, H + "<Bob> ]: Done (1s)"],
  ["AdresseWarden", false, H + "<Bob> Players can join at https://pirate.wdn.gg (instance 1)"],
  ["AdresseWarden", false, H + "[Not Secure] <Bob> [Geyser-Spigot] Players can join at pirate.wdn.gg (instance 1)"],
  ["AdresseWarden", false, H + "* Bob Players can join at pirate.wdn.gg (instance 1)"],
  ["CodeConnexion", false, H + "<Bob> To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code PIRATE12 to authenticate."],
  ["CodeConnexion", false, H + "[Not Secure] <Bob> open the page https://www.microsoft.com/link and enter the code PIRATE12 to authenticate"],
  ["CodeConnexion", false, H + "Bob issued server command: /me open the page https://www.microsoft.com/link and enter the code PIRATE12 to authenticate"],
  ["Connecte", false, H + "<Bob> Successfully authenticated as Pirate (1) with 0/1000 friends"],
  // Formes relevées sur de vrais serveurs (lignes-console.txt).
  ["Sauvegardee", true, H + "System chat: Saved the game"],
  ["Connecte", true, H + "[Geyser-Spigot] [mcxboxbroadcast] [Primary Session] Successfully authenticated as ServeurTest (2535400000000000) with 3/1000 friends"],
  ["CodeConnexion", true, H + "[Geyser-Spigot] [mcxboxbroadcast] [Auth] To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code ABCD1234 to authenticate."],
  ["AdresseWarden", true, H + "[Geyser-Spigot] Registered with the external signaling service. Players can join at https://lagon.wdn.gg (instance gs_1234)."],
  ["Connecte", true, "[18:05:40] [MCXboxBroadcast Thread-1/INFO]: [Geyser-Spigot] [mcxboxbroadcast] [Primary Session] Successfully authenticated as ServeurTest (2535400000000000) with 3/1000 friends"],
  // Les mêmes textes écrits dans le chat par un joueur, sous les deux en-têtes (le chat relevé :
  // « [Async Chat Thread - #0/INFO]: [Not Secure] <Pseudo> texte ») : rien ne doit être détecté.
  ...[H, "[18:05:40] [Async Chat Thread - #0/INFO]: "].flatMap((h) => [
    ["Rejoint", false, h + "[Not Secure] <Bob> System chat: Notch joined the game"],
    ["Rejoint", false, h + "<Bob> System chat: @a joined the game"],
    ["Rejoint", false, h + "* Bob System chat: Notch joined the game"],
    ["Quitte", false, h + "[Not Secure] <Bob> System chat: Kenzo92 left the game"],
    ["Sauvegardee", false, h + "[Not Secure] <Bob> System chat: Saved the game"],
    ["Sauvegardee", false, h + "<Bob> System chat: Saved the game"],
    ["Sauvegardee", false, h + "* Bob System chat: Saved the game"],
    ["Sauvegardee", false, h + "Bob issued server command: /me System chat: Saved the game"],
    ["Pret", false, h + '[Not Secure] <Bob> Done (16.209s)! For help, type "help"'],
    ["AdresseWarden", false, h + "[Not Secure] <Bob> [Geyser-Spigot] Registered with the external signaling service. Players can join at https://pirate.wdn.gg (instance gs_1)."],
    ["AdresseWarden", false, h + "<Bob> Registered with the external signaling service. Players can join at https://pirate.wdn.gg (instance gs_1)."],
    ["Connecte", false, h + "[Not Secure] <Bob> [Geyser-Spigot] [mcxboxbroadcast] [Primary Session] Successfully authenticated as Pirate (1) with 0/1000 friends"],
    ["CodeConnexion", false, h + "[Not Secure] <Bob> [Geyser-Spigot] [mcxboxbroadcast] [Auth] To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code PIRATE12 to authenticate."],
    ["CodeConnexion", false, h + "* Bob [Geyser-Spigot] [mcxboxbroadcast] [Auth] To sign in, use a web browser to open the page https://www.microsoft.com/link and enter the code PIRATE12 to authenticate."],
  ]),
  // « [Not Secure] » ne compte jamais pour une étiquette de plugin, à aucune place (si l'en-tête
  // l'avalait, ces lignes seraient détectées).
  ["Sauvegardee", false, H + "[Not Secure] Saved the game"],
  ["Sauvegardee", false, H + "[Geyser-Spigot] [Not Secure] Saved the game"],
  ["Sauvegardee", false, H + "[Geyser-Spigot] [mcxboxbroadcast] [Not Secure] Saved the game"],
  // La suite d'une ligne coupée par un pseudo de la 1.8 : sans son heure, elle ne compte pas.
  ["Rejoint", false, "INFO]: Kenzo92 joined the game"],
  ["Quitte", false, "x/INFO]: Notch left the game"],
  ["Sauvegardee", false, "Saved the game"],
  ["Rejoint", true, "[24déc.2026 18:05:40.123] [Server thread/INFO] [minecraft/MinecraftServer]: Kenzo92 joined the game"],
  // Pas plus de trois étiquettes, pas plus de deux mots dans une étiquette.
  ["Sauvegardee", false, H + "[a] [b] [c] [d] Saved the game"],
  ["Sauvegardee", false, H + "[une étiquette imprévue] Saved the game"],
  // Lignes voisines relevées dans les mêmes journaux : aucune n'est l'événement cherché.
  ["Sauvegardee", false, "[15:52:16] [Server thread/INFO]: System chat: Saving the game (this may take a moment!)"],
  ["Quitte", false, "[15:52:49] [Server thread/INFO]: Kenzo92 lost connection: Disconnected"],
  ["Rejoint", false, "[15:37:59] [Server thread/INFO]: Kenzo92[/IP] logged in with entity id 79 at ([minecraft:overworld]-997.39, 102.0, 874.97)"],
  ["Rejoint", false, "[16:38:54] [Async Chat Thread - #0/INFO]: [Not Secure] <Kenzo92> allo"],
];
// Lignes réelles relevées par l'opérateur (une par ligne : « Expression<TAB>ligne », # = commentaire) :
// toutes doivent être détectées.
const reelles = process.argv[3];
let nReelles = 0;
if (reelles && existsSync(reelles))
  for (const l of readFileSync(reelles, "utf8").split(/\r?\n/)) {
    if (!l.trim() || l.startsWith("#")) continue;
    const i = l.indexOf("\t");
    if (i < 0) { console.log("ECHEC ligne réelle mal formée (attendu : Expression<TAB>ligne) : " + l); process.exit(1); }
    cas.push([l.slice(0, i), true, l.slice(i + 1)]); nReelles++;
  }
let ok = 0, ko = 0;
for (const [nom, attendu, ligne] of cas) {
  const bon = detecte(nom, ligne) === attendu;
  console.log((bon ? "OK   " : "ECHEC") + " " + nom + (attendu ? " détecte : " : " ignore  : ") + ligne);
  bon ? ok++ : ko++;
}
console.log("\nlignes réelles : " + nReelles);
console.log(ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);

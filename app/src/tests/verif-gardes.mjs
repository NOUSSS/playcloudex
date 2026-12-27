// Les passages obligés du code, lus dans le source sans rien lancer. Un échec dit quoi faire : passer par la garde, ou ranger
// ici ce qui n'en a pas besoin. Usage : node verif-gardes.mjs <dépôt>
import { readFileSync, readdirSync } from "node:fs";
const depot = process.argv[2], lire = (f) => readFileSync(depot + "/" + f, "utf8").replace(/\r\n/g, "\n");
const fichiers = (dossier, fin) => readdirSync(depot + "/" + dossier).filter((f) => fin.test(f)).map((f) => dossier + "/" + f);
const cs = fichiers("app/src", /\.cs$/).map(lire).join("\n"), jeu = lire("app/src/worker/cloudex-serveurs.js"), site = lire("site/worker.js");
let fautes = 0;
const dire = (nom, bon, quoi) => { console.log((bon ? "OK    " : "ECHEC ") + nom + (bon ? "" : " : " + quoi)); if (!bon) fautes++; };
// Une méthode ou une fonction entière, jusqu'à l'accolade à son niveau.
const corps = (source, debut, marge) => { const i = source.indexOf("\n" + marge + debut), j = i < 0 ? -1 : source.indexOf("\n" + marge + "}", i); return j < 0 ? null : source.slice(i, j); };
const gardee = (source, marge) => (debut, garde, quoi) => { const c = corps(source, debut, marge); dire(debut, c && garde.test(c), c ? quoi : "introuvable : mets son nouveau nom ici"); };
const appli = gardee(cs, "        "), worker = gardee(jeu, "");

// Publier sans partir du dossier de ce PC passerait devant une partie pas encore envoyée.
for (const m of ["async void MajPluginsSeule()", "async void ChangerReglages(Dictionary<string, object> message)", "async Task<string> FaireRetour(string id)", "public bool PartieAEnvoyer(long generation)", "void ExigerMondeLibre()"])
  appli(m, /\bsync(hro)?\.EnvoiEnAttente/, "ne teste pas synchro.EnvoiEnAttente");

// « save-all flush » fige le jeu jusqu'à la dernière écriture ; sans lui, la copie prend des tronçons à moitié écrits.
appli("async Task<bool> EnvoyerEnJeu()", /await Enregistrer\("save-all"\);(?:.|\n)*\bSecondesAvantFlush\b(?:.|\n)*await Enregistrer\("save-all flush"\)(?:.|\n)*synchro\.Preparer\(/,
  "dans l'ordre : Enregistrer(\"save-all\"), l'attente SecondesAvantFlush, Enregistrer(\"save-all flush\"), puis synchro.Preparer");
dire("« save-all flush »", (cs.match(/"save-all flush"/g) || []).length === 1, "il fige le jeu : une écriture du monde passe par EnvoyerEnJeu, qui le prépare");
// Serveur neuf : le jeu se lance pendant le premier envoi, et la place n'est rendue qu'une fois tout arrivé.
appli("async void Demarrer()", /generation == 0 && (?:.|\n)*await CommencerPremierEnvoi\(\)(?:(?!premierEnvoi)(?:.|\n))*LancerServeur\(\);/, "fait attendre le premier envoi (des jars, surtout) avant de lancer le jeu");
appli("async Task<bool> CommencerPremierEnvoi()", /Cadence\.Joueurs = \(\) => [^;]*Etat\.EnLigne/, "ne limite plus l'envoi une fois le serveur en ligne : le ping des joueurs monte à plusieurs secondes");
appli("async Task<bool> CommencerPremierEnvoi()", /\bpremierEnvoi = FinirPremierEnvoi\([^\n]*\);\n\s*return true;/, "attend la fin du premier envoi : le jeu attendrait avec lui");
appli("async Task<bool> CommencerPremierEnvoi()", /\.Modde\) return null;/, "ne met plus Fabric et NeoForge à part : les joueurs n'auraient pas de mods à installer pendant l'envoi");
appli("void SynchroniserAvantDemarrage(", /synchro\.Reconnaitre\(generation\);(?:.|\n)*synchro\.Local;/, "ne reconnaît plus un envoi de ce PC dont la réponse s'est perdue : la partie serait mise de côté");
appli("public Manifeste Publier(", /sansReponse\.Add\(/, "ne note plus ce qu'il publie : une réponse perdue ne serait jamais reconnue");
appli("public static void EnvoyerObjet(", /Cadence\.Attendre\(bloc\)/, "envoie sans limite pendant une partie : le ping des joueurs monte à plusieurs secondes");
appli("async Task Liberer(bool passer, bool ajour = false)", /await premierEnvoi;\n(?:.|\n)*jeton = null;/, "rend la place avant la fin du premier envoi : le serveur ne serait que sur ce PC");

// Le serveur d'un autre cloud ne lance ni ne pose rien ici sans un oui donné sur ce PC.
for (const m of ["async void Demarrer()", "async void PrendreRelais()", "async void RevenirA(string id)", "async void Reparer(string accord)", "async void Rattraper()", "void RecevoirDAvance(DateTime t)",
  "async void SuivrePack()", "async Task<Dictionary<string, object>> PackInstaller(", "async void CacheJavaEnAttente()", "bool LancementRefuse()"])
  appli(m, /\bif \([^\n]*ConfianceAFaire\(\)|\|\| ConfianceAFaire\(\)\) return;/, "ne teste pas ConfianceAFaire()");
for (const m of ["void LancerServeur()", "void LancerPalworld()"]) appli(m, /^[^\n]*\n[^\n]*\n +\{\n +if \(LancementRefuse\(\)\) return;/, "doit commencer par « if (LancementRefuse()) return; »");
appli("bool ConfianceAFaire()", /if \(actuel == null \|\| EstAdmin \|\| Connexion\.DOrigine\) return false;/, "seuls l'admin et le cloud d'origine (Connexion.DOrigine) se passent de la question");
appli("async void SuivrePack()", /!Connexion\.MemeCloud\(chez\)\) return;/, "les mods suivent le cloud qui les a posés, pas l'identifiant du serveur");
appli("async void ExecuterOrdre(Dictionary<string, object> m)", /if \(OrdresAvecAccord\.Contains\(nom\)\) await ExigerConfiance\(\);/, "ne demande plus la confiance avant un ordre du site");
appli("async Task ExigerAccordDuSite(string pour, string question, int attente)", /^ +await ExigerAccordIci\(/m, "ne demande plus l'accord sur ce PC");
// Chaque méthode qui demande un ticket de connexion : il ne part qu'au site que le cloud vient de donner. OrdresPoste le rend au
// lien qui l'a demandé.
const parMethode = cs.split(/\n(?=        (?:[\w<>\[\],]+ )+\w+\([^;\n]*\n        \{)/).filter((m) => /(?<!void )\bTicketDuSite\(/.test(m)).map((m) => m.slice(0, m.indexOf("\n        }\n")));
const sansSite = parMethode.filter((m) => !m.includes("void OrdresPoste()") && !/\w != Instance\.SiteConfirme\b/.test(m)).map((m) => m.split("\n")[0].trim());
dire("ticket de connexion (" + parMethode.length + " envois)", parMethode.length > 1 && !sansSite.length, sansSite + " : compare d'abord le site à Instance.SiteConfirme");
// Ordres du site qui ne lancent ni ne posent rien d'un serveur : ils lisent, règlent, arrêtent ou publient.
const SANS_LANCER = new Set(("adminRetirer adminsLire annulerPassage arretVide arreter bedrock boxAnnuler boxOuvrir boxPasser boxRevoir codeAjouter commande compteCouper compteLire compteRejoindre consolesAnnuler consolesLire consolesOuvrir "
  + "creationInfos creer creerAnnuler creerChezMoi diagnostic distance droitsChanger droitsLire inviter joueurGerer joueursLire laisserTourner lienChanger logicielChanger memeJoueur modpackChanger modsChanger modsLire ouvrirIci "
  + "parefeu passer phraseChanger phraseMontrer placeLiberer placeLire pseudo reglagesChanger reglagesLire renoncer retours sauvegardesLire serveurSupprimer stockageLire stockageReconnecter ticketAppareil").split(" "));
const accord = new Set(((/OrdresAvecAccord = new HashSet<string> \{([^}]*)\}/.exec(cs) || [])[1] || "").match(/\w+/g)), ordres = [...new Set([...cs.matchAll(/\bordres\["(\w+)"\] =/g)].map((m) => m[1]))];
const perdus = ordres.filter((o) => accord.has(o) === SANS_LANCER.has(o));
dire("ordres du site (" + ordres.length + ")", ordres.length > 40 && ["heberger", "prendre", "packInstaller", "sauvegardeRevenir", "reparer"].every((o) => accord.has(o)) && !perdus.length,
  perdus + " : s'il lance ou pose quelque chose d'un serveur, dans OrdresAvecAccord (Canal.cs) ; sinon dans SANS_LANCER, ici");
const relayes = new Set([.../^const ORDRES = \{([\s\S]*?)\n\};/m.exec(readFileSync(depot + "/app/src/worker/canal.js", "utf8"))[1].matchAll(/(\w+): \{/g)].map((m) => m[1])), sourds = ordres.filter((o) => !relayes.has(o));
dire("ordres relayés par le cloud (" + relayes.size + ")", !sourds.length, sourds + " : à ajouter à ORDRES (worker/canal.js), sinon le site répond « Ça n'existe pas encore »");
// Une box muette n'est attendue qu'une fois au lancement.
appli("public static Box.Ouverture Ouvrir(string proto, int externe, int interne, string ipLocale, Action<string> journal", /Task\.Run\(\(\) => OuvrirWindows\((?:.|\n)*return Box\.Ouvrir\(/, "l'objet de Windows cherche pendant que Box cherche, pas après");
appli("async void EssayerDirect()", /await annoncer\(null\)(?:.|\n)*ConnexionDirecte\.Ouvrir\(/, "un port ouvert à la main est annoncé avant de chercher la box");
// Programmes lancés : ceux du dossier d'un serveur après LancementRefuse, les autres sans rien y lire.
const LANCEURS = ("LancerServeur ExtrairePaper CacheSain LancerGarde Lancer PremierLancement Creer Tour LancerInstalleur LancerSteamCmd Commande OuvrirParefeu SuivreRelier OuvrirPageBox "
  + "Main MessageRecu OuvrirLien OuvrirCloudflare ActionDomaine VerifierMaj LienSuivi OuvrirGroupe DepuisLeZip").split(" ");
let methode = "";
const lanceurs = new Set();
for (const l of cs.split("\n")) {
  const m = /^        (?:[\w<>\[\],]+ )+(\w+)\([^;]*$/.exec(l);
  if (m) methode = m[1];
  if (/new ProcessStartInfo\(|\bProcess\.Start\(/.test(l)) lanceurs.add(methode);
}
const nouveaux = [...lanceurs].filter((m) => !LANCEURS.includes(m));
dire("programmes lancés", lanceurs.size > 8 && !nouveaux.length, nouveaux + " : si le programme vient du dossier d'un serveur, il se lance après LancementRefuse() ; range ensuite la méthode ici");

// Les arguments de l'appli : un lien cliqué ne peut pas y glisser d'option. Un lien ne dit pas non plus où va un code.
dire("arguments de l'appli", (cs.match(/GetCommandLineArgs\(\)/g) || []).length === 1, "lis LienCloudex.Recus, jamais Environment.GetCommandLineArgs()");
const parSite = cs.replace(corps(cs, "public static Groupe PourLien(", "        "), "").match(/\b(?!Instance\.)\w+\.Site == [^\n]*/g) || [];
dire("groupe d'un site", !parSite.length, "un nom de site ne choisit pas un groupe : demande au site son cloud, puis Connexion.MemeCloud (" + parSite + ")");
const notes = (cs.match(/\bGroupes\.NoterSite\([^\n]*/g) || []).filter((l) => !l.startsWith("Groupes.NoterSite(Chemins.Racine, g, siteDuCloud);"));
dire("site noté pour un groupe", !notes.length && !/siteDuCloud = (?!null|await Task\.Run\(\(\) => Instance\.SiteDuCloud\()/.test(cs), "seulement celui que son cloud donne (Instance.SiteDuCloud) : " + notes);

// Workers et site.
for (const f of [...fichiers("app/src/worker", /\.js$/), ...fichiers("site", /\.js$/)]) {
  const libres = lire(f).split("\n").filter((l) => /new DecompressionStream\(|\b(?:inflate|gunzip|unzip)\w*Sync\(/.test(l) && !/lireBorne\(|finDuTexte\(|auPlus\(|pipeTo\(empreinte\)|maxOutputLength/.test(l));
  dire(f + " : fichiers gonflés", !libres.length, "décompresse avec une taille maximale (lireBorne, auPlus) : " + libres.map((l) => l.trim()));
}
dire("lireBorne (mcp-monde.js)", /if \(n > max\) \{/.test(corps(lire("app/src/worker/mcp-monde.js"), "export async function lireBorne(flux, max)", "") || ""), "ne s'arrête plus à max");
worker("async function lireBorne(flux, max)", /> max/, "ne s'arrête plus à max");
worker("function lireNbt(octets, octetsGardes)", /if \(n < 0 \|\| [^\n]*throw(?:.|\n)*\+\+valeurs > NBT_VALEURS/, "une longueur négative ou un fichier sans fin doit être refusé");
worker("function bornerAcces(a)", /garder\(a\.prevenus,(?:.|\n)*garder\(a\.nouveaux,(?:.|\n)*garder\(a\.ipsRefusees,/, "une table que des inconnus remplissent reste bornée");
// Ce que la page tire d'un fichier est gardé sous le code qui l'a lu : LECTEURS cite toutes les fonctions par où passe une lecture.
{
  const lecteurs = ((/const LECTEURS = \[([^\]]*)\]/.exec(jeu) || [])[1] || "").match(/\w+/g) || [], lectures = [...jeu.matchAll(/\n( *)[^\n]* tirerDesFichiers\("[^]*?\n\1\}/g)].map((m) => m[0].slice(m[0].indexOf("tirerDesFichiers") + 16));
  const fonctions = new Map([...jeu.matchAll(/^(?:async )?function (\w+)\([^]*?^\}|^const (\w+) = (?:async )?(?:\w+|\([^)]*\)) => (?:\{\n[^]*?^\}|.*)/gm)].map((m) => [m[1] || m[2], m[0]]));
  for (const [ligne] of jeu.matchAll(/^const [A-Z_]+ = [\d.].*/gm)) for (const [, nom] of ligne.matchAll(/\b([A-Z_]+) = [\d.]/g)) fonctions.set(nom, "");   // les limites aussi
  for (const [, nom] of jeu.matchAll(/^const ([A-Z_]+) = (?:Object|\{|\[)/gm)) fonctions.set(nom, "");   // et les tables
  const oublies = [...new Set([...lectures, ...lecteurs.map((n) => fonctions.get(n) || "")].join("\n").match(/\w+/g))].filter((n) => fonctions.has(n) && !lecteurs.includes(n));
  dire("lectures gardées par fichier (" + lectures.length + ")", lectures.length === (jeu.match(/ tirerDesFichiers\("/g) || []).length && lectures.length > 0 && lecteurs.length && !oublies.length, "ajoute à LECTEURS (cloudex-serveurs.js) : " + oublies + ", sinon la page garde des jours ce que l'ancien code avait lu");
}
dire("pages du site", (site.match(/\bENTETES_PAGE\b/g) || []).length === 2 && !/script-src[^"]*'unsafe-(?:inline|eval)'/.test(site), "une page part par servirPage, sans 'unsafe-inline' : ses scripts y sont permis un par un");

for (const f of fichiers("site", /\.html$/)) {
  const poses = lire(f).match(/<(?!link )[a-z][^<>]*\son[a-z]+=[^<>]*/g) || [];
  dire(f + " : scripts", !poses.length, "un onclick= ne part pas (servirPage) : addEventListener, dans un <script> de la page (" + poses + ")");
}

// Serveur PvP : ce qui se bâtit avant « Done », tout le monde l'attend à chaque démarrage. Seul le lobby prend ses tronçons au monde.
const pinceaux = [...lire("app/src/pvp/src/com/cloudex/pvp/Pvp.java").matchAll(/new Monde\.Pinceau\(\w+(?:\.\w+)*\)/g)].length;
dire("PvP : bâti avant « Done »", pinceaux === 1, pinceaux + " pinceaux dans Pvp.java, un seul permis (le lobby) : une salle ou une arène se bâtit dans un Travaux.Lot");
// Paper laisse 30 s pour couper avant de convertir un monde : sautées sur la copie d'un import, gardées partout ailleurs.
dire("import d'un monde", (cs.match(/disableMigrationDelay/g) || []).length === 1 && /bool importe = SourceMinecraft != null;(?:.|\n)*\(importe \? "-Dpaper\.disableMigrationDelay=true " : ""\)/.test(corps(cs, "void PremierLancement(string temp, ListeMods mods)", "        "))
  && /MondesSolo\.Copier\(SourceMinecraft, temp,(?:.|\n)*PremierLancement\(temp, mods\)/.test(corps(cs, "Dictionary<string, object> LancerMinecraft(", "        ")), "-Dpaper.disableMigrationDelay=true au premier lancement d'un monde importé, après sa copie, et nulle part ailleurs");

// Publication : dépôt public, une PR d'inconnu lance ces workflows.
for (const f of fichiers(".github/workflows", /\.ya?ml$/)) {
  const y = lire(f).replace(/(^|\s)#.*$/gm, ""), nom = f.split("/").pop(), pr = /\bpull_request\b/.test(y.slice(0, y.indexOf("\njobs:\n")));
  const [tete, ...taches] = y.slice(y.indexOf("\njobs:\n") + 6).split(/\n(?=  [\w-]+:\n)/);
  dire(nom + " : machines", !tete.trim() && [...y.matchAll(/runs-on:(.*)/g)].every((m) => /^ (ubuntu|windows)-latest$/.test(m[1].trimEnd())), "seulement celles de GitHub, jamais une à soi");
  dire(nom + " : actions", [...y.matchAll(/uses:\s*(\S+)/g)].every((m) => m[1].startsWith("./") || /@[0-9a-f]{40}$/.test(m[1])), "chaque action par son commit entier, pas par un nom de version");
  dire(nom + " : déclencheurs", !/pull_request_target|workflow_run|issue_comment/.test(y), "aucun qui donne les droits du dépôt à une PR d'inconnu");
  dire(nom + " : textes d'inconnus", !/\$\{\{[^}]*github\.(?:head_ref|event\.(?:pull_request|issue|comment|review|head_commit|commits))/.test(y), "passe-les par env:, jamais dans une commande");
  dire(nom + " : droits", /^permissions:\n(?:  [\w-]+: (?:read|none)\n)+/m.test(y) && !/: write/.test(y.slice(0, y.indexOf("\njobs:\n"))) && (!pr || taches.every((t) => !/secrets\.|: write/.test(t) || /^    if: [^\n]*github\.event_name != 'pull_request'/m.test(t))), "lecture seule, et ni secret ni écriture sur une PR");
}
dire("version.yml : paquet", /download-artifact(?:.|\n)*\| sha256sum --check --strict && (?:.|\n)*gh /.test(lire(".github/workflows/version.yml").replace(/(^|\s)#.*$/gm, "")), "les fichiers publiés sont comparés à leurs empreintes juste avant");
process.exit(fautes ? 1 : 0);

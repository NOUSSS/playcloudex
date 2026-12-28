#!/bin/sh
# Vérifie Cloudex hors Windows, sans réseau ni secret. Prérequis : Node 22 ou plus récent, python3.
# Usage : sh app/src/tests/verifier.sh [page | interface | parcours | reste]
#   Sans argument, tout. « page », « interface » et « parcours » : seulement ce banc de navigateur ; « reste » : tout sauf eux. La CI
#   donne une machine à chacun, car un navigateur occupe tous les cœurs.
#   MONDE_PALWORLD=<dossier d'un monde Palworld> : ajoute le banc Palworld.
#   PARTIE_COOP=<dossier d'une partie Palworld en coop> : la convertit aussi en mémoire.
#   DLL_WEBVIEW2=<dossier des DLL WebView2> : compile aussi le C# et l'essaie sous mono (voir essais-mono.sh).
#   BANC_INTERFACE=1 : ajoute le banc de l'interface (Playwright et son Chromium) et les parcours (avec miniflare).
#   DEPUIS=<commit> : saute les groupes lents (site, page, interface, parcours, mono) que rien n'a touchés depuis.
set -e
unset CAS   # un seul cas (morceaux.mjs) : jamais ici
ICI="$(cd "$(dirname "$0")" && pwd)"
D="$(cd "$ICI/../../.." && pwd)"
banc() { node --import "$ICI/wasm-loader.mjs" "$@"; }
WORKER="$D/app/src/worker/cloudex-serveurs.js"

# Tout part ensemble : ces groupes attendent (minuteries, navigateur) plus qu'ils ne calculent. Leurs sorties
# s'affichent à la fin, dans l'ordre.
SORTIES="$(mktemp -d)"; GROUPES=; N=0
trap 'for g in $GROUPES; do kill "${g#*:}" 2>/dev/null || true; done; rm -rf "$SORTIES"' EXIT
trap 'exit 1' TERM INT
PARTIE_VOULUE="$1"
veut() { [ -z "$PARTIE_VOULUE" ] || [ "$PARTIE_VOULUE" = "$1" ]; }
veut page || veut interface || veut parcours || veut reste || { echo "partie inconnue : $1"; exit 2; }
# groupe <titre> <commande> : la lance en fond.
groupe() { N=$((N + 1)); echo "$1" > "$SORTIES/$N.titre"; shift; "$@" > "$SORTIES/$N" 2>&1 & GROUPES="$GROUPES $N:$!"; }
# touche <chemins> : vrai si l'un d'eux, ou la vérification elle-même, a changé depuis DEPUIS (toujours vrai sans DEPUIS).
[ -z "$DEPUIS" ] || git -C "$D" diff --name-only --no-renames "$DEPUIS" > "$SORTIES/changes"
touche() { [ -z "$DEPUIS" ] || grep -qE "^($1|app/src/tests/verifier\.sh|\.github/workflows/verifier\.yml)" "$SORTIES/changes"; }
# lent <titre> <chemins> <commande> : un groupe, sauté si rien de ce qu'il vérifie n'a changé.
lent() { titre="$1"; if touche "$2"; then shift 2; groupe "$titre" "$@"; else groupe "$titre" echo "Sauté : rien de ce qu'il vérifie n'a changé"; fi; }

syntaxe() {
  set -e
  for f in app/src/worker/cloudex-serveurs.js app/src/worker/canal.js app/src/worker/regions.js app/src/worker/blocs.js app/src/worker/semaine.js app/src/worker/recap.js app/src/worker/palworld.js app/src/worker/palworld-donnees.js \
           app/src/worker/mcp.js app/src/worker/mcp-outils.js app/src/worker/mcp-monde.js app/src/worker/mcp-mots.js \
           app/src/worker/mcp-agents.js app/src/worker/mcp-images.js app/src/worker/commun.js app/src/worker/rapports.js \
           app/src/coop/coop.js site/worker.js site/pack.js app/src/navigateur/hote-factice.js app/src/navigateur/servir.mjs; do
    node --input-type=module --check < "$D/$f" || { echo "syntaxe : $f"; exit 1; }   # « node --check fichier » laisse passer un module cassé
  done
  # Fichier généré, aux lignes trop longues pour être relues : rien que des données.
  node -e 'require("fs").readFileSync(process.argv[1], "utf8").split(/[\r\n\u2028\u2029]+/).forEach((l, i) => {
  const m = /^export const [A-Z]+ = (.*);$/.exec(l);
  try { if (m) JSON.parse(m[1]); else if (l && !l.startsWith("//")) throw 0; } catch (e) { console.error("palworld-donnees.js, bloc " + (i + 1) + " : autre chose que des données"); process.exit(1); }
  })' "$D/app/src/worker/palworld-donnees.js"
  node "$ICI/scripts-des-pages.mjs" "$D/app/ui/index.html" "$D/site/index.html" "$D/site/liste.html" "$D/site/serveur.html" "$D/site/utilitaire.html" \
    "$D/site/pilote.html" "$D/site/joueurs.html" "$D/site/gestion.html" "$D/site/mods.html" "$D/site/poste.html" "$D/site/consoles.html" "$D/site/wrapped.html"
}
csharp5() { python3 "$ICI/verif-csharp5.py" "$D/app/src" && node "$ICI/verif-attentes.mjs" "$D/app/src" && node "$ICI/verif-gardes.mjs" "$D"; }

if veut reste && [ -n "$DLL_WEBVIEW2" ]; then
  lent "Vrai code de l'appli (mono)" 'app/src/[^/]*\.cs|app/src/icone|app/src/(plugin|garde|coop|worker|pvp)/|app/src/tests/(essai|compiler-linux|worker-local|wasm-|verif-csharp5)' \
    sh "$ICI/essais-mono.sh" "$D" "$DLL_WEBVIEW2"
fi
if veut page; then
  lent "Banc de la page d'un serveur (navigateur)" 'site/|app/src/tests/(banc-page-site|faux-site|morceaux|attente)' node "$ICI/banc-page-site.mjs" "$D"
fi
if veut interface && [ -n "$BANC_INTERFACE$PARTIE_VOULUE" ]; then
  lent "Banc de l'interface (Chromium)" 'app/ui/|site/|app/src/navigateur/|app/src/Cloudex\.cs|app/src/tests/(banc-interface|faux-site|morceaux|attente)' node "$ICI/banc-interface.mjs" "$D"
fi
if veut parcours && [ -n "$BANC_INTERFACE$PARTIE_VOULUE" ]; then
  lent "Parcours complets (navigateur et vrais Workers)" 'app/ui/|site/|app/src/(worker|navigateur)/|app/src/[^/]*\.cs|app/src/tests/(parcours|faux-|attente)' node "$ICI/parcours.mjs" "$D"
fi
if veut reste; then
  groupe "Syntaxe des scripts" syntaxe
  groupe "Règles du C# 5" csharp5
  groupe "Attentes et oublis des bancs" node "$ICI/verif-bancs.mjs" "$ICI"
  groupe "Rien de privé" node "$ICI/verif-prive.mjs" "$D"
  groupe "Commentaires et textes courts" node "$ICI/verif-ecrits.mjs" "$D" $DEPUIS
  groupe "Consignes des agents" node "$ICI/verif-consignes.mjs" "$D" $DEPUIS
  groupe "Icônes et composants de l'interface" node "$ICI/verif-interface.mjs" "$D"
  groupe "Code mort et copies" node "$ICI/verif-code-mort.mjs" "$D"
  groupe "Banc des liens" node "$ICI/banc-liens.mjs" "$D"
  groupe "Banc de la console" node "$ICI/banc-console.mjs" "$D" "$ICI/lignes-console.txt"
  groupe "Banc des liaisons" node "$ICI/banc-liaisons.mjs" "$D"
  groupe "Banc du Worker" banc "$ICI/banc-worker.mjs" "$WORKER"
  groupe "Banc du Worker, calcul à part" env CALCUL_A_PART=1 node --import "$ICI/wasm-loader.mjs" "$ICI/banc-worker.mjs" "$WORKER"
  groupe "Banc du compte et du lien avec les PC" banc "$ICI/banc-canal.mjs" "$WORKER"
  groupe "Banc des sauvegardes Palworld abîmées" banc "$ICI/banc-sav.mjs" "$D" $MONDE_PALWORLD
  groupe "Banc des parties Palworld en coop" node "$ICI/banc-coop.mjs" "$D" $PARTIE_COOP
  groupe "Banc des repères" banc "$ICI/banc-reperes.mjs" "$D"
  lent "Banc du site" 'site/|app/src/worker/|app/src/tests/(banc-site|wasm-)' banc "$ICI/banc-site.mjs" "$D"
  groupe "Banc « qui peut entrer »" banc "$ICI/banc-acces.mjs" "$WORKER"
  groupe "Banc du MCP (cloudex-mcp)" node "$ICI/banc-mcp.mjs" "$D"
  groupe "Banc de l'adresse MCP commune" node "$ICI/banc-commun.mjs" "$D"
  groupe "Banc du registre et du ménage" banc "$ICI/banc-registre.mjs" "$WORKER"
  groupe "Banc du registre et du ménage, calcul à part" env CALCUL_A_PART=1 node --import "$ICI/wasm-loader.mjs" "$ICI/banc-registre.mjs" "$WORKER"
  [ -z "$MONDE_PALWORLD" ] || groupe "Banc Palworld" banc "$ICI/banc-palworld.mjs" "$WORKER" "$MONDE_PALWORLD"
fi

ECHECS=
for g in $GROUPES; do
  n="${g%%:*}"; titre="$(cat "$SORTIES/$n.titre")"
  code=0; wait "${g#*:}" || code=$?
  echo "== $titre"; cat "$SORTIES/$n"
  [ $code = 0 ] || ECHECS="$ECHECS
  $titre"
done
[ -z "$ECHECS" ] || { echo "== En échec :$ECHECS"; exit 1; }
echo "== Tout est bon"

#!/bin/sh
# Vérifie Cloudex hors Windows, sans réseau ni secret. Prérequis : Node 22 ou plus récent, python3.
# Usage : sh app/src/tests/verifier.sh
#   MONDE_PALWORLD=<dossier d'un monde Palworld> : ajoute le banc Palworld.
#   PARTIE_COOP=<dossier d'une partie Palworld en coop> : la convertit aussi en mémoire.
#   DLL_WEBVIEW2=<dossier des DLL WebView2> : compile aussi le C# et l'essaie sous mono (voir essais-mono.sh).
#   BANC_INTERFACE=1 : ajoute le banc de l'interface (Playwright et son Chromium).
#   DEPUIS=<commit> : saute les groupes lents (site, page, interface, mono) que rien n'a touchés depuis.
set -e
unset CAS   # un seul cas (morceaux.mjs) : jamais ici
ICI="$(cd "$(dirname "$0")" && pwd)"
D="$(cd "$ICI/../../.." && pwd)"
banc() { node --import "$ICI/wasm-loader.mjs" "$@"; }

# Ces groupes passent leur temps à attendre (minuteries, navigateur) : lancés ensemble dès le début,
# leur sortie s'affiche à leur place plus bas.
LENTS="$(mktemp -d)"
trap 'kill $SITE $PAGE $INTERFACE $MONO 2>/dev/null || true; rm -rf "$LENTS"' EXIT
attendre() { [ -n "$1" ] || { echo "Sauté : rien de ce qu'il vérifie n'a changé"; return 0; }; code=0; wait "$1" || code=$?; cat "$LENTS/$2"; return $code; }
# touche <chemins> : vrai si l'un d'eux, ou la vérification elle-même, a changé depuis DEPUIS (toujours vrai sans DEPUIS).
[ -z "$DEPUIS" ] || git -C "$D" diff --name-only --no-renames "$DEPUIS" > "$LENTS/changes"
touche() { [ -z "$DEPUIS" ] || grep -qE "^($1|app/src/tests/verifier\.sh|\.github/workflows/verifier\.yml)" "$LENTS/changes"; }
SITE= PAGE= INTERFACE= MONO=
if touche 'site/|app/src/worker/|app/src/tests/(banc-site|wasm-)'; then
  node --import "$ICI/wasm-loader.mjs" "$ICI/banc-site.mjs" "$D" > "$LENTS/site" 2>&1 & SITE=$!
fi
if touche 'site/|app/src/tests/(banc-page-site|faux-site|morceaux)'; then
  node "$ICI/banc-page-site.mjs" "$D" > "$LENTS/page" 2>&1 & PAGE=$!
fi
if [ -n "$BANC_INTERFACE" ] && touche 'app/ui/|site/|app/src/navigateur/|app/src/Cloudex\.cs|app/src/tests/(banc-interface|faux-site|morceaux)'; then
  node "$ICI/banc-interface.mjs" "$D" > "$LENTS/interface" 2>&1 & INTERFACE=$!
fi
if [ -n "$DLL_WEBVIEW2" ] && touche 'app/src/[^/]*\.cs|app/src/icone|app/src/(plugin|garde|coop|worker|pvp)/|app/src/tests/(essai|compiler-linux|worker-local|wasm-|verif-csharp5)'; then
  sh "$ICI/essais-mono.sh" "$D" "$DLL_WEBVIEW2" > "$LENTS/mono" 2>&1 & MONO=$!
fi

echo "== Syntaxe des scripts"
for f in app/src/worker/cloudex-serveurs.js app/src/worker/canal.js app/src/worker/palworld.js app/src/worker/palworld-donnees.js \
         app/src/worker/mcp.js app/src/worker/mcp-outils.js app/src/worker/mcp-monde.js app/src/worker/mcp-mots.js \
         app/src/worker/mcp-agents.js app/src/worker/mcp-images.js \
         app/src/coop/coop.js site/worker.js site/pack.js app/src/navigateur/hote-factice.js app/src/navigateur/servir.mjs; do
  node --check "$D/$f"
done
# Fichier généré, aux lignes trop longues pour être relues : rien que des données.
node -e 'require("fs").readFileSync(process.argv[1], "utf8").split(/[\r\n\u2028\u2029]+/).forEach((l, i) => {
  const m = /^export const [A-Z]+ = (.*);$/.exec(l);
  try { if (m) JSON.parse(m[1]); else if (l && !l.startsWith("//")) throw 0; } catch (e) { console.error("palworld-donnees.js, bloc " + (i + 1) + " : autre chose que des données"); process.exit(1); }
})' "$D/app/src/worker/palworld-donnees.js"
node "$ICI/scripts-des-pages.mjs" "$D/app/ui/index.html" "$D/site/index.html" "$D/site/liste.html" "$D/site/serveur.html" "$D/site/utilitaire.html" \
  "$D/site/pilote.html" "$D/site/joueurs.html" "$D/site/gestion.html" "$D/site/mods.html" "$D/site/poste.html" "$D/site/consoles.html"

echo "== Règles du C# 5"
python3 "$ICI/verif-csharp5.py" "$D/app/src"
node "$ICI/verif-attentes.mjs" "$D/app/src"
node "$ICI/verif-gardes.mjs" "$D"
echo "== Rien de privé"
node "$ICI/verif-prive.mjs" "$D"
echo "== Commentaires et textes courts"
node "$ICI/verif-ecrits.mjs" "$D" $DEPUIS
echo "== Consignes des agents"
node "$ICI/verif-consignes.mjs" "$D"
echo "== Icônes et composants de l'interface"
node "$ICI/verif-interface.mjs" "$D"
echo "== Banc des liens"
node "$ICI/banc-liens.mjs" "$D"
echo "== Banc de la console"
node "$ICI/banc-console.mjs" "$D" "$ICI/lignes-console.txt"

echo "== Banc des liaisons"
node "$ICI/banc-liaisons.mjs" "$D"
echo "== Banc du Worker"
banc "$ICI/banc-worker.mjs" "$D/app/src/worker/cloudex-serveurs.js"
echo "== Banc du compte et du lien avec les PC"
banc "$ICI/banc-canal.mjs" "$D/app/src/worker/cloudex-serveurs.js"
CALCUL_A_PART=1 banc "$ICI/banc-worker.mjs" "$D/app/src/worker/cloudex-serveurs.js"
echo "== Banc des sauvegardes Palworld abîmées"
banc "$ICI/banc-sav.mjs" "$D" $MONDE_PALWORLD
echo "== Banc des parties Palworld en coop"
node "$ICI/banc-coop.mjs" "$D" $PARTIE_COOP
echo "== Banc des repères"
banc "$ICI/banc-reperes.mjs" "$D"
echo "== Banc du site"
attendre "$SITE" site
echo "== Banc de la page d'un serveur (navigateur)"
attendre "$PAGE" page
echo "== Banc « qui peut entrer »"
banc "$ICI/banc-acces.mjs" "$D/app/src/worker/cloudex-serveurs.js"
echo "== Banc du MCP (cloudex-mcp)"
node "$ICI/banc-mcp.mjs" "$D"
echo "== Banc du registre et du ménage"
banc "$ICI/banc-registre.mjs" "$D/app/src/worker/cloudex-serveurs.js"
CALCUL_A_PART=1 banc "$ICI/banc-registre.mjs" "$D/app/src/worker/cloudex-serveurs.js"
if [ -n "$MONDE_PALWORLD" ]; then
  echo "== Banc Palworld"
  banc "$ICI/banc-palworld.mjs" "$D/app/src/worker/cloudex-serveurs.js" "$MONDE_PALWORLD"
fi
if [ -n "$BANC_INTERFACE" ]; then
  echo "== Banc de l'interface (Chromium)"
  attendre "$INTERFACE" interface
fi
if [ -n "$DLL_WEBVIEW2" ]; then
  echo "== Vrai code de l'appli (mono)"
  attendre "$MONO" mono
fi
echo "== Tout est bon"

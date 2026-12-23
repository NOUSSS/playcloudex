#!/bin/sh
# Vérifie Cloudex hors Windows, sans réseau ni secret : syntaxe des scripts, règles du C# 5, bancs
# en mémoire (Worker survie-gifi, site, repères, « qui peut entrer »).
# Usage : sh app/src/tests/verifier.sh
#   MONDE_PALWORLD=<dossier d'un monde Palworld> : ajoute le banc Palworld (il lui faut un vrai monde).
#   PARTIE_COOP=<dossier d'une partie Palworld en coop> : la convertit aussi en mémoire (rien n'est écrit).
#   DLL_WEBVIEW2=<dossier des DLL WebView2>      : compile aussi le C# avec mcs (voir compiler-linux.sh).
#   BANC_INTERFACE=1                             : ajoute le banc de l'interface (il lui faut Playwright et son Chromium).
# Prérequis : Node 22 ou plus récent, python3.
set -e
ICI="$(cd "$(dirname "$0")" && pwd)"
D="$(cd "$ICI/../../.." && pwd)"
banc() { node --import "$ICI/wasm-loader.mjs" "$@"; }

# Trois bancs passent leur temps à attendre (minuteries, navigateur) : à la suite, ils prenaient trois
# minutes sur quatre. Lancés ensemble dès le début, leur sortie s'affiche à leur place plus bas.
LENTS="$(mktemp -d)"
trap 'kill $SITE $PAGE $INTERFACE 2>/dev/null || true; rm -rf "$LENTS"' EXIT
attendre() { code=0; wait "$1" || code=$?; cat "$LENTS/$2"; return $code; }
node --import "$ICI/wasm-loader.mjs" "$ICI/banc-site.mjs" "$D" > "$LENTS/site" 2>&1 & SITE=$!
node "$ICI/banc-page-site.mjs" "$D" > "$LENTS/page" 2>&1 & PAGE=$!
INTERFACE=
if [ -n "$BANC_INTERFACE" ]; then
  node "$ICI/banc-interface.mjs" "$D" > "$LENTS/interface" 2>&1 & INTERFACE=$!
fi

echo "== Syntaxe des scripts"
for f in app/src/worker/survie-gifi.js app/src/worker/palworld.js app/src/worker/palworld-donnees.js \
         app/src/worker/mcp.js app/src/worker/mcp-outils.js app/src/worker/mcp-monde.js app/src/worker/mcp-mots.js \
         app/src/worker/mcp-agents.js app/src/worker/mcp-images.js \
         app/src/coop/coop.js site/worker.js app/src/navigateur/hote-factice.js app/src/navigateur/servir.mjs; do
  node --check "$D/$f"
done
node "$ICI/scripts-des-pages.mjs" "$D/app/ui/index.html" "$D/site/index.html" "$D/site/liste.html" "$D/site/serveur.html" "$D/site/utilitaire.html"

echo "== Règles du C# 5"
python3 "$ICI/verif-csharp5.py" "$D/app/src"
node "$ICI/verif-attentes.mjs" "$D/app/src"
node "$ICI/verif-gardes.mjs" "$D"
echo "== Consignes des agents"
node "$ICI/verif-consignes.mjs" "$D"
echo "== Icônes et composants de l'interface"
node "$ICI/verif-interface.mjs" "$D"
echo "== Banc des liens"
node "$ICI/banc-liens.mjs" "$D"
echo "== Banc du vocabulaire"
node "$ICI/banc-vocabulaire.mjs" "$D"
echo "== Banc de la console"
node "$ICI/banc-console.mjs" "$D" "$ICI/lignes-console.txt"

echo "== Banc des liaisons"
node "$ICI/banc-liaisons.mjs" "$D"
echo "== Banc du Worker"
banc "$ICI/banc-worker.mjs" "$D/app/src/worker/survie-gifi.js"
echo "== Banc des sauvegardes Palworld abîmées"
banc "$ICI/banc-sav.mjs" "$D" $MONDE_PALWORLD
echo "== Banc des parties Palworld en coop"
node "$ICI/banc-coop.mjs" "$D" $PARTIE_COOP
echo "== Banc des repères"
banc "$ICI/banc-reperes.mjs" "$D"
echo "== Banc du site"
attendre $SITE site
echo "== Banc de la page d'un serveur (navigateur)"
attendre $PAGE page
echo "== Banc « qui peut entrer »"
banc "$ICI/banc-acces.mjs" "$D/app/src/worker/survie-gifi.js"
echo "== Banc du MCP (cloudex-mcp)"
node "$ICI/banc-mcp.mjs" "$D"
echo "== Banc du registre et du ménage"
banc "$ICI/banc-registre.mjs" "$D/app/src/worker/survie-gifi.js"
if [ -n "$MONDE_PALWORLD" ]; then
  echo "== Banc Palworld"
  banc "$ICI/banc-palworld.mjs" "$D/app/src/worker/survie-gifi.js" "$MONDE_PALWORLD"
fi
if [ -n "$BANC_INTERFACE" ]; then
  echo "== Banc de l'interface (Chromium)"
  attendre $INTERFACE interface
fi
if [ -n "$DLL_WEBVIEW2" ]; then
  echo "== Compilation du C# (mcs)"
  sh "$ICI/compiler-linux.sh" "$D" "$DLL_WEBVIEW2"
  if command -v mono >/dev/null 2>&1; then
    echo "== Essai des gardes de la mise à jour (mono)"
    mcs -codepage:utf8 -out:/tmp/build/essai-majappli.exe "$ICI/essai-majappli.cs"
    mono /tmp/build/essai-majappli.exe /tmp/build/Cloudex.exe
    echo "== Essai des sauvegardes Palworld entières (mono)"
    mcs -codepage:utf8 -out:/tmp/build/essai-sav.exe "$ICI/essai-sav.cs"
    mono /tmp/build/essai-sav.exe /tmp/build/Cloudex.exe
  fi
  if command -v mono >/dev/null 2>&1; then
    echo "== Essai des dossiers du monde Minecraft (mono)"
    mcs -codepage:utf8 -out:/tmp/build/essai-monde-minecraft.exe "$ICI/essai-monde-minecraft.cs"
    mono /tmp/build/essai-monde-minecraft.exe /tmp/build/Cloudex.exe
    echo "== Essai des mondes de ce PC à importer (mono)"
    mcs -langversion:5 -codepage:utf8 -out:/tmp/build/essai-mondes.exe "$ICI/essai-mondes.cs"
    mono /tmp/build/essai-mondes.exe /tmp/build/Cloudex.exe
    echo "== Essai d'un remplacement ou d'une création interrompus (mono)"
    mcs -langversion:5 -codepage:utf8 -out:/tmp/build/essai-remplacer.exe "$ICI/essai-remplacer.cs"
    mono /tmp/build/essai-remplacer.exe /tmp/build/Cloudex.exe
    echo "== Essai de la récupération du monde et de son annulation (mono)"
    TRAVAIL=$(mktemp -d)
    mkdir -p "$TRAVAIL/objets"
    node "$ICI/essai-reception.mjs" 8471 "$TRAVAIL/objets" & FAUX=$!
    sleep 1
    mcs -codepage:utf8 -out:/tmp/build/essai-reception.exe "$ICI/essai-reception.cs"
    mono /tmp/build/essai-reception.exe /tmp/build/Cloudex.exe 8471 "$TRAVAIL" || { kill $FAUX; exit 1; }
    kill $FAUX; rm -rf "$TRAVAIL"
    echo "== Essai de l'envoi des régions par différence, contre le vrai Worker (mono)"
    TRAVAIL=$(mktemp -d)
    node --import "$ICI/wasm-loader.mjs" "$ICI/worker-local.mjs" 8472 "$D/app/src/worker/survie-gifi.js" & LOCAL=$!
    sleep 1
    mcs -codepage:utf8 -r:System.Web.Extensions.dll -out:/tmp/build/essai-envoi-difference.exe "$ICI/essai-envoi-difference.cs"
    mono /tmp/build/essai-envoi-difference.exe /tmp/build/Cloudex.exe 8472 "$TRAVAIL" || { kill $LOCAL; exit 1; }
    kill $LOCAL; rm -rf "$TRAVAIL"
    echo "== Essai de l'installation guidée, contre un faux Cloudflare (mono)"
    TRAVAIL=$(mktemp -d)
    cp /tmp/build/Cloudex.exe "$TRAVAIL/"
    node --import "$ICI/wasm-loader.mjs" "$ICI/essai-installation.mjs" 8473 "$D/app/src/worker/survie-gifi.js" & FAUX=$!
    sleep 1
    mcs -langversion:5 -codepage:utf8 -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -out:"$TRAVAIL/essai-installation.exe" "$ICI/essai-installation.cs"
    mono "$TRAVAIL/essai-installation.exe" 8473 "$D" || { kill $FAUX; exit 1; }
    kill $FAUX; rm -rf "$TRAVAIL"
    echo "== Essai des options de test (mono)"
    mcs -codepage:utf8 -out:/tmp/build/essai-options.exe "$ICI/essai-options.cs"
    mono /tmp/build/essai-options.exe /tmp/build/Cloudex.exe
    echo "== Essai des réglages d'un serveur (mono)"
    mcs -langversion:5 -codepage:utf8 -out:/tmp/build/essai-reglages.exe "$ICI/essai-reglages.cs"
    mono /tmp/build/essai-reglages.exe /tmp/build/Cloudex.exe
  fi
  if command -v mono >/dev/null 2>&1; then
    echo "== Essai des liens cloudex:// (mono)"
    mcs -codepage:utf8 -out:/tmp/build/essai-lien-cloudex.exe "$ICI/essai-lien-cloudex.cs"
    mono /tmp/build/essai-lien-cloudex.exe /tmp/build/Cloudex.exe
    echo "== Essai de l'ouverture d'un port de la box : UPnP, PCP, NAT-PMP (mono)"
    node "$ICI/essai-box.mjs" 19000 15351 18790 & BOX=$!
    sleep 1
    mcs -codepage:utf8 -out:/tmp/build/essai-box.exe "$ICI/essai-box.cs"
    mono /tmp/build/essai-box.exe /tmp/build/Cloudex.exe 19000 15351 18790 || { kill $BOX; exit 1; }
    kill $BOX
    echo "== Essai des optimisations d'office (mono)"
    mcs -codepage:utf8 -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Web.Extensions.dll \
      -out:/tmp/build/essai-optimisation.exe "$ICI/essai-optimisation.cs"
    mono /tmp/build/essai-optimisation.exe /tmp/build/Cloudex.exe
  fi
fi
echo "== Tout est bon"

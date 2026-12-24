#!/bin/sh
# Compile l'appli hors Windows et passe les essai-*.cs dessus, contre de faux serveurs locaux.
# Lancé par verifier.sh. Dossier et ports à lui (sous 32768, d'où partent les connexions sortantes) : deux
# vérifications tournent parfois sur la même machine.
# Prérequis : mono-devel. Usage : essais-mono.sh <dépôt> <dossier des DLL WebView2>
set -e
ICI="$(cd "$(dirname "$0")" && pwd)"
D="$1"; T="$(mktemp -d)"; P=$((20000 + $$ % 1300 * 9)); BOX= FAUX=
trap 'kill $BOX $FAUX 2>/dev/null || true; rm -rf "$T"' EXIT
trap 'exit 1' TERM INT

compiler() { mcs -langversion:5 -codepage:utf8 -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -out:"$T/essai-$1.exe" "$ICI/essai-$1.cs"; }
# essai <nom> <arguments> : compile l'essai, puis le lance sur l'appli.
essai() { nom="$1"; shift; compiler "$nom"; mono "$T/essai-$nom.exe" "$T/Cloudex.exe" "$@"; }
# ecoute <port> : attend que le faux serveur réponde.
ecoute() { python3 -c 'import socket, sys, time
for _ in range(300):
    try: socket.create_connection(("127.0.0.1", int(sys.argv[1])), 1).close(); sys.exit(0)
    except OSError: time.sleep(0.1)
sys.exit("personne sur le port " + sys.argv[1])' "$1"; }

echo "== Compilation du C# (mcs)"
sh "$ICI/compiler-linux.sh" "$D" "$2" "$T/Cloudex.exe"
# Une minute, presque toute en attente : en même temps que les autres.
node "$ICI/essai-box.mjs" $((P + 4)) $((P + 5)) $((P + 6)) > "$T/box-faux.txt" 2>&1 & FAUX=$!
(ecoute $((P + 6)) && essai box $((P + 4)) $((P + 5)) $((P + 6))) > "$T/box.txt" 2>&1 & BOX=$!

echo "== Essai des gardes de la mise à jour (mono)"
mkdir "$T/maj"; cp "$T/Cloudex.exe" "$T/maj/"
compiler majappli; mv "$T/essai-majappli.exe" "$T/maj/"
mono "$T/maj/essai-majappli.exe" "$T/maj/Cloudex.exe"
echo "== Essai des sauvegardes Palworld entières (mono)"
essai sav
echo "== Essai de Steam muet au lancement de Palworld (mono)"
mkdir "$T/palworld"; cp "$T/Cloudex.exe" "$T/palworld/"
compiler palworld; mv "$T/essai-palworld.exe" "$T/palworld/"
mono "$T/palworld/essai-palworld.exe"
echo "== Essai des dossiers du monde Minecraft (mono)"
essai monde-minecraft
echo "== Essai des mondes de ce PC à importer (mono)"
essai mondes
echo "== Essai d'un remplacement ou d'une création interrompus (mono)"
essai remplacer
echo "== Essai de la récupération du monde et de son annulation (mono)"
mkdir -p "$T/reception/objets"
node "$ICI/essai-reception.mjs" $((P + 1)) "$T/reception/objets" & FAUX="$FAUX $!"
ecoute $((P + 1))
essai reception $((P + 1)) "$T/reception"
echo "== Essai de l'envoi du monde et du tour d'hôte, contre le vrai Worker (mono)"
node --import "$ICI/wasm-loader.mjs" "$ICI/worker-local.mjs" $((P + 2)) "$D/app/src/worker/cloudex-serveurs.js" & FAUX="$FAUX $!"
ecoute $((P + 2))
essai envoi-difference $((P + 2)) "$T/envoi"
echo "== Essai de la réparation d'un monde effacé dans R2, contre le vrai Worker (mono)"
node --import "$ICI/wasm-loader.mjs" "$ICI/worker-local.mjs" $((P + 8)) "$D/app/src/worker/cloudex-serveurs.js" & FAUX="$FAUX $!"
ecoute $((P + 8))
mkdir "$T/reparer"; cp "$T/Cloudex.exe" "$T/reparer/"
compiler reparer; mv "$T/essai-reparer.exe" "$T/reparer/"
mono "$T/reparer/essai-reparer.exe" "$T/reparer/Cloudex.exe" $((P + 8)) "$T/reparer/essai"
echo "== Essai de l'installation guidée, contre un faux Cloudflare (mono)"
node --import "$ICI/wasm-loader.mjs" "$ICI/essai-installation.mjs" $((P + 3)) "$D/app/src/worker/cloudex-serveurs.js" & FAUX="$FAUX $!"
ecoute $((P + 3))
mkdir "$T/installation"; cp "$T/Cloudex.exe" "$T/installation/"
compiler installation; mv "$T/essai-installation.exe" "$T/installation/"
mono "$T/installation/essai-installation.exe" $((P + 3)) "$D"
echo "== Essai des options de test (mono)"
essai options
echo "== Essai des réglages d'un serveur (mono)"
essai reglages
echo "== Essai des liens cloudex:// (mono)"
essai lien-cloudex
echo "== Essai des optimisations d'office (mono)"
essai optimisation
echo "== Essai de l'ouverture d'un port de la box : UPnP, PCP, NAT-PMP (mono)"
code=0; wait $BOX || code=$?; BOX=
cat "$T/box.txt"
exit $code

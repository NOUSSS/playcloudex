#!/bin/sh
# Compile l'appli hors Windows et passe les essai-*.cs dessus, contre de faux serveurs locaux. Tous à la fois : ils
# passent leur temps à attendre.
# Lancé par verifier.sh. Dossier et ports à lui (sous 32768, d'où partent les connexions sortantes) : deux
# vérifications tournent parfois sur la même machine.
# Prérequis : mono-devel. Usage : essais-mono.sh <dépôt> <dossier des DLL WebView2>
set -e
ICI="$(cd "$(dirname "$0")" && pwd)"
D="$1"; T="$(mktemp -d)"; P=$((20000 + $$ % 380 * 32)); ESSAIS= LISTE= FAUX=
trap 'kill $ESSAIS $FAUX 2>/dev/null || true; rm -rf "$T"' EXIT
trap 'exit 1' TERM INT

compiler() { mcs -langversion:5 -codepage:utf8 -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -out:"$T/$1/essai-$1.exe" "$ICI/essai-$1.cs" "$2"; }
# essai <nom> <titre> <arguments> : compile l'essai puis le lance, en fond, dans un dossier à lui où l'appli est
# copiée ; « appli » en premier argument devient le chemin de cette copie. HOME et TMPDIR y sont aussi : ce que
# l'appli écrit ne se croise pas.
essai() {
  nom="$1"; titre="$2"; shift 2
  dossier="$T/$nom"; mkdir -p "$dossier/tmp"; cp "$T/Cloudex.exe" "$dossier/"
  if [ "$1" = appli ]; then shift; set -- "$dossier/Cloudex.exe" "$@"; fi
  (export HOME="$dossier" TMPDIR="$dossier/tmp"; compiler "$nom" "$ICI/essai-commun.cs" && exec mono "$dossier/essai-$nom.exe" "$@") > "$dossier.txt" 2>&1 &
  suivre $! "$nom" "$titre"
}
suivre() { ESSAIS="$ESSAIS $1"; LISTE="$LISTE $1:$2"; echo "== $3 (mono)" > "$T/$2.titre"; }
# ecoute <port> : attend que le faux serveur réponde.
ecoute() { python3 -c 'import socket, sys, time
for _ in range(300):
    try: socket.create_connection(("127.0.0.1", int(sys.argv[1])), 1).close(); sys.exit(0)
    except OSError: time.sleep(0.1)
sys.exit("personne sur le port " + sys.argv[1])' "$1"; }
# faux <programme node et ses arguments> : un faux serveur, en fond.
faux() { node "$@" & FAUX="$FAUX $!"; }
worker() { faux --import "$ICI/wasm-loader.mjs" "$ICI/$1.mjs" "$2" "$D/app/src/worker/cloudex-serveurs.js"; }

echo "== Compilation du C# (mcs)"
sh "$ICI/compiler-linux.sh" "$D" "$2" "$T/Cloudex.exe"
export MONO_PATH="$2"   # la fenêtre a un champ de WebView2

mkdir -p "$T/reception/objets"
faux "$ICI/essai-reception.mjs" $((P + 1)) "$T/reception/objets"
worker worker-local $((P + 2))
worker worker-local $((P + 3))
worker essai-installation $((P + 4))

essai majappli "Essai des gardes de la mise à jour" appli
essai sav "Essai des sauvegardes Palworld entières" appli
essai palworld "Essai de Steam muet au lancement de Palworld"
essai monde-minecraft "Essai des dossiers du monde Minecraft" appli
essai mondes "Essai des mondes de ce PC à importer" appli
essai remplacer "Essai d'un remplacement ou d'une création interrompus" appli
essai options "Essai des options de test" appli
essai reglages "Essai des réglages d'un serveur" appli
essai lien-cloudex "Essai des liens cloudex://" appli
essai optimisation "Essai des optimisations d'office" appli
essai plantage "Essai du rapport de plantage" appli
# Une fausse box et quatre ports par groupe.
mkdir "$T/box"; compiler box "$ICI/essai-commun.cs"
for g in 1 2 3 4 5 6 7; do
  b=$((P + g * 4))
  faux "$ICI/essai-box.mjs" $b $((b + 1)) $((b + 2))
  (ecoute $((b + 2)) && exec mono "$T/box/essai-box.exe" "$T/Cloudex.exe" $b $((b + 1)) $((b + 2)) $g) > "$T/box-$g.txt" 2>&1 &
  suivre $! box-$g "Essai de l'ouverture d'un port de la box, UPnP, PCP, NAT-PMP, groupe $g"
done
ecoute $((P + 1))
essai reception "Essai de la récupération du monde et de son annulation" appli $((P + 1)) "$T/reception"
ecoute $((P + 2))
essai envoi-difference "Essai de l'envoi du monde et du tour d'hôte, contre le vrai Worker" appli $((P + 2)) "$T/envoi"
ecoute $((P + 3))
essai reparer "Essai de la réparation d'un monde effacé dans R2, contre le vrai Worker" appli $((P + 3)) "$T/reparer/essai"
ecoute $((P + 4))
essai installation "Essai de l'installation guidée, contre un faux Cloudflare" $((P + 4)) "$D"

code=0
for e in $LISTE; do
  wait "${e%%:*}" || { code=1; echo "ECHEC de l'essai qui suit" >> "$T/${e#*:}.titre"; }
  cat "$T/${e#*:}.titre" "$T/${e#*:}.txt"
done
exit $code

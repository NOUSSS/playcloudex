#!/bin/sh
# Compile le plugin PVP et prépare server.jar. Demande un JDK 25 et PandaSpigot 1.8.8 déjà lancé une fois
# (il range la 1.8.8 corrigée dans cache/).
#   JDK=<dossier du JDK> SERVEUR=<dossier d'un serveur PandaSpigot> sh construire.sh <dossier de sortie>
# Sortie : PVP.jar (plugin) ; avec PANDA=<pandaspigot-NNN.jar>, aussi server.jar (voir Lanceur.java).
set -e
cd "$(dirname "$0")"
sortie=${1:?dossier de sortie}
mkdir -p "$sortie"
sortie=$(cd "$sortie" && pwd)
t=$(mktemp -d)
trap 'rm -rf "$t"' EXIT
w() { if command -v cygpath >/dev/null; then cygpath -w "$1"; else echo "$1"; fi; }
"$JDK/bin/javac" --release 25 -encoding UTF-8 -Xlint:-options -nowarn -cp "$(w "$SERVEUR/cache/patched_1.8.8.jar")" -d "$(w "$t/c")" src/com/cloudex/pvp/*.java
cp plugin.yml config.yml "$t/c/"
"$JDK/bin/jar" --create --file "$(w "$sortie/PVP.jar")" -C "$(w "$t/c")" .
echo "PVP.jar : $(wc -c < "$sortie/PVP.jar") octets"
[ -n "$PANDA" ] || exit 0
# server.jar : celui de PandaSpigot, avec Lanceur devant.
cp "$PANDA" "$sortie/server.jar"
printf 'Main-Class: com.cloudex.pvp.Lanceur\n' > "$t/m"
"$JDK/bin/jar" --update --file "$(w "$sortie/server.jar")" --manifest "$(w "$t/m")" -C "$(w "$t/c")" com/cloudex/pvp/Lanceur.class 2>/dev/null
echo "server.jar : $(wc -c < "$sortie/server.jar") octets"

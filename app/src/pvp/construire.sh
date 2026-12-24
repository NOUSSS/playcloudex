#!/bin/sh
# Compile le plugin PVP et prépare server.jar. Demande un JDK 25 et PandaSpigot 1.8.8 déjà lancé une fois
# (il range la 1.8.8 corrigée dans cache/).
#   JDK=<dossier du JDK> SERVEUR=<dossier d'un serveur PandaSpigot> sh construire.sh <dossier de sortie>
# Sortie : PVP.jar. PandaSpigot est pris par l'appli, à la version de serveur.json ; pour un essai sans elle,
# PANDA=<pandaspigot-NNN.jar> fait aussi le server.jar (voir Lanceur.java).
set -e
cd "$(dirname "$0")"
sortie=${1:?dossier de sortie}
mkdir -p "$sortie"
sortie=$(cd "$sortie" && pwd)
t=$(mktemp -d)
trap 'rm -rf "$t"' EXIT
w() { if command -v cygpath >/dev/null; then cygpath -w "$1"; else echo "$1"; fi; }
"$JDK/bin/javac" --release 25 -encoding UTF-8 -Xlint:-options -nowarn -cp "$(w "$SERVEUR/cache/patched_1.8.8.jar")" -d "$(w "$t/c")" src/com/cloudex/pvp/*.java
cp config.yml "$t/c/"
# Tout ce dont l'appli a besoin pour monter et tenir à jour un serveur PvP voyage dans le jar (app/src/Pvp.cs).
version=$(date -u +%Y%m%d%H%M)
sed "s/\"@VERSION@\".*/\"$version\"/" plugin.yml > "$t/c/plugin.yml"
mkdir -p "$t/c/cloudex"
cp -r reglages serveur.json "$t/c/cloudex/"
"$JDK/bin/jar" --create --file "$(w "$sortie/PVP.jar")" -C "$(w "$t/c")" .
echo "PVP.jar : $(wc -c < "$sortie/PVP.jar") octets"
[ -n "$PANDA" ] || exit 0
# server.jar : celui de PandaSpigot, avec Lanceur devant.
cp "$PANDA" "$sortie/server.jar"
printf 'Main-Class: com.cloudex.pvp.Lanceur\n' > "$t/m"
"$JDK/bin/jar" --update --file "$(w "$sortie/server.jar")" --manifest "$(w "$t/m")" -C "$(w "$t/c")" com/cloudex/pvp/Lanceur.class 2>/dev/null
echo "server.jar : $(wc -c < "$sortie/server.jar") octets"

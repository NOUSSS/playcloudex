#!/bin/sh
# Recompile le plugin Paper « Cloudex » (repères en jeu) et pose le jar à côté, dans
# app/src/plugin/Cloudex.jar : compiler.ps1 le met dans l'exe, qui le pose dans chaque serveur.
# Prérequis : JDK 25 (JAVA_HOME) et Maven ; l'API de Paper vient de repo.papermc.io.
# Le jar est reproductible (outputTimestamp du pom) : sans changement des sources, il ne change pas.
set -e
cd "$(dirname "$0")"
mvn -q -B package
cp target/Cloudex.jar Cloudex.jar
sha256sum Cloudex.jar

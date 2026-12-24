#!/bin/sh
# Recompile Cloudex.jar, que compiler.ps1 met dans l'exe. Prérequis : JDK 25 (JAVA_HOME) et Maven. Jar
# reproductible : sans changement des sources, il ne change pas.
set -e
cd "$(dirname "$0")"
mvn -q -B package
cp target/Cloudex.jar Cloudex.jar
sha256sum Cloudex.jar

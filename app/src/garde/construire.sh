#!/bin/sh
# Recompile Garde.jar, que compiler.ps1 met dans l'exe. Prérequis : JDK 25 (JAVA_HOME). Jar reproductible
# (dates fixes).
set -e
cd "$(dirname "$0")"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
"$JAVA_HOME/bin/javac" --release 21 -encoding UTF-8 -d "$T/c" Garde.java
printf 'Premain-Class: Garde\n' > "$T/m"
"$JAVA_HOME/bin/jar" --create --file Garde.jar --manifest "$T/m" --date 2026-01-01T00:00:00Z -C "$T/c" .
sha256sum Garde.jar

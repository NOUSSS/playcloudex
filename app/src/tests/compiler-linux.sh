#!/bin/sh
# Vérifie que Cloudex compile hors Windows (mono-mcs, C# 5, assemblies de référence .NET 4.8).
# Prérequis : sudo apt-get install -y mono-devel ; DLL WebView2 du paquet NuGet Microsoft.Web.WebView2 (lib/net462).
# Usage : compiler-linux.sh <dépôt cloudex> <dossier des DLL WebView2> [sortie]
set -e
D="$1"; B="$2"; O="${3:-/tmp/build/Cloudex.exe}"; A=/usr/lib/mono/4.8-api
mkdir -p "$(dirname "$O")"; cd "$D/app/src"
# mcs laisse passer ce que le csc de Windows (C# 5) refuse : await dans un catch, $"…", ?., nameof.
python3 "$(dirname "$0")/verif-csharp5.py" .
# Ressources en gzip, comme compiler.ps1.
RES="$(mktemp -d)"
MODULES=$(RES="$RES" node -e 'const { readFileSync, writeFileSync } = require("fs");
const p = JSON.parse(readFileSync("worker/installation.json", "utf8"));
const l = [["worker/installation.json", "installation.json"], ["icone.ico", "icone.ico"], ["plugin/Cloudex.jar", "Cloudex.jar"], ["garde/Garde.jar", "Garde.jar"], ["pvp/PVP.jar", "PVP.jar"], ["coop/coop.js", "coop.js"],
  ["worker/ooz.wasm", "ooz.wasm"], ...[...new Set(p.workers.flatMap((w) => Object.keys(w.modules).map((m) => w.dossier + "/" + m)))].map((m) => ["../../" + m, m])];
console.log(l.map(([f, nom]) => { const gz = process.env.RES + "/" + nom.replace(/\//g, "_") + ".gz";
  writeFileSync(gz, require("zlib").gzipSync(readFileSync(f))); return "-resource:" + gz + "," + nom + ".gz"; }).join(" "))')
mcs -nostdlib -noconfig -lib:$A -lib:$A/Facades -r:mscorlib.dll -r:System.dll -r:System.Core.dll -r:System.Xml.dll -r:System.Net.Http.dll \
  -langversion:5 -codepage:utf8 -target:winexe -platform:x64 -optimize+ -out:"$O" \
  -win32icon:icone.ico $MODULES \
  -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Security.dll \
  -r:"$B/Microsoft.Web.WebView2.Core.dll" -r:"$B/Microsoft.Web.WebView2.WinForms.dll" \
  Cloudex.cs Nuage.cs Serveurs.cs Creation.cs Joueurs.cs Palworld.cs Consoles.cs Sauvegardes.cs Box.cs Direct.cs Compte.cs Canal.cs CanalGestion.cs CanalJoueurs.cs Droits.cs CanalMods.cs MemeJoueur.cs PackJoueur.cs Mods.cs Modpacks.cs Pvp.cs CanalPoste.cs Mondes.cs Installation.cs Adresses.cs Versions.cs Stockage.cs Reglages.cs Publiee.cs Allegement.cs Regions.cs Reparation.cs Fenetre.cs Groupes.cs Plantage.cs
rm -rf "$RES"

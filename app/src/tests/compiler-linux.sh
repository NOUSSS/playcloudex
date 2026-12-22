#!/bin/sh
# Vérifie que Cloudex compile hors Windows (mono-mcs, C# 5, assemblies de référence .NET 4.8).
# Prérequis : sudo apt-get install -y mono-devel ; DLL WebView2 du paquet NuGet Microsoft.Web.WebView2 (lib/net462).
# Usage : compiler-linux.sh <dépôt cloudex> <dossier des DLL WebView2> [sortie]
set -e
D="$1"; B="$2"; O="${3:-/tmp/build/Cloudex.exe}"; A=/usr/lib/mono/4.8-api
mkdir -p "$(dirname "$O")"; cd "$D/app/src"
# mcs laisse passer ce que le csc de Windows (C# 5) refuse : await dans un catch, $"…", ?., nameof.
python3 "$(dirname "$0")/verif-csharp5.py" .
# Modules des Workers de l'installation guidée, comme compiler.ps1.
MODULES=$(node -e 'const p = JSON.parse(require("fs").readFileSync("worker/installation.json", "utf8"));
console.log(["-resource:worker/installation.json,installation.json", ...p.workers.flatMap((w) => Object.keys(w.modules).map((m) => "-resource:../../" + w.dossier + "/" + m + "," + w.dossier + "/" + m))].join(" "))')
mcs -nostdlib -noconfig -lib:$A -lib:$A/Facades -r:mscorlib.dll -r:System.dll -r:System.Core.dll -r:System.Xml.dll -r:System.Net.Http.dll \
  -langversion:5 -codepage:utf8 -target:winexe -platform:x64 -optimize+ -out:"$O" \
  -win32icon:icone.ico -resource:icone.ico,icone.ico -resource:plugin/Cloudex.jar,Cloudex.jar \
  -resource:coop/coop.js,coop.js -resource:worker/ooz.wasm,ooz.wasm $MODULES \
  -r:System.Web.Extensions.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Security.dll \
  -r:"$B/Microsoft.Web.WebView2.Core.dll" -r:"$B/Microsoft.Web.WebView2.WinForms.dll" \
  Cloudex.cs Nuage.cs Serveurs.cs Creation.cs Joueurs.cs JoueursSotf.cs Sotf.cs Palworld.cs Consoles.cs Sauvegardes.cs Box.cs Direct.cs Compte.cs Mondes.cs Installation.cs Adresses.cs Versions.cs Stockage.cs Reglages.cs Publiee.cs

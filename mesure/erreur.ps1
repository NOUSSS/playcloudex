. $PSScriptRoot\commun.ps1
$pt = 21778; $u = "https://cloud.essai.test:$pt"
$l = ([uri](Resolve-Path "$m\..\app\src\tests\wasm-loader.mjs").Path).AbsoluteUri; $w = ([uri](Resolve-Path "$m\..\app\src\worker\cloudex-serveurs.js").Path).AbsoluteUri
Titre 'premier envoi, vrai Worker : 900, 1000 et 1500 fichiers nouveaux'
foreach ($n in 900, 1000, 1500) { foreach ($e in '', 'libre') { 1..2 | ForEach-Object { $env:PFX = "$t\c.pfx"; $p = Start-Process node '--import', $l, "$m\worker-mesure.mjs", $pt, $w -PassThru -NoNewWindow; $env:PFX = ''; Start-Sleep 3; $pc = "$d\p$n"; Remove-Item $pc -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $pc | Out-Null
  $env:ERR = $e; & $t\mesure.exe $exe $u $pc petits $n | Out-Null; "-- $n fichiers, limite $(if ($e) { 'levée (essai)' } else { 'de .NET (appli)' }), $_"; & $t\mesure.exe $exe $u $pc envoyer | Select-String 'Publier|TOTAL'; Stop-Process $p; Start-Sleep 1 } } }
Titre 'premier envoi de 300 régions (1,4 Go), 50 ms, limite levée'; $env:ERR = 'libre'; node $m\monde.mjs "$d\n300" 300 4096; $b = Nuage $pt "$d\n300" $true; New-Item -ItemType Directory "$d\pc" | Out-Null; & $t\mesure.exe $exe $u "$d\pc" recevoir 1 | Out-Null
1..5 | ForEach-Object { curl.exe -s "$u/regle?delai=50" --ssl-no-revoke | Out-Null; & $t\mesure.exe $exe $u "$d\pc" envoyer | Select-String 'Preparer|Publier|TOTAL'; "requêtes $(curl.exe -s "$u/compte" --ssl-no-revoke)" }

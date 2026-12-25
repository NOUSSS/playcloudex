. $PSScriptRoot\commun.ps1
$pt = 21778; $u = "https://cloud.essai.test:$pt"; $env:MUTER = "$m\muter.mjs"; node $m\faux-paper.mjs "$d\fp"; node $m\monde-envoi.mjs "$d\fp" "$d\m300" 300
$l = ([uri](Resolve-Path "$m\..\app\src\tests\wasm-loader.mjs").Path).AbsoluteUri; $w = ([uri](Resolve-Path "$m\..\app\src\worker\cloudex-serveurs.js").Path).AbsoluteUri
Titre 'envoi en jeu : 300 régions, 5 puis 0 changées, 50 ms (vrai Worker en local)'
foreach ($c in @(5, ''), @(5, 'cng'), @(0, ''), @(20, ''), @(20, 'cng')) { $env:PFX = "$t\c.pfx"; $p = Start-Process node '--import', $l, "$m\worker-mesure.mjs", $pt, $w -PassThru -NoNewWindow; $env:PFX = ''; Start-Sleep 3; $env:SHA = $c[1]; $env:ETIQ = "sha=$($c[1]) "; & $t\envoi.exe $exe $u "$d\m300" 300 $c[0] 5 50 0 0; Stop-Process $p; Start-Sleep 1 }
Titre 'premier envoi de 300 régions, 50 ms'; $env:SHA = ''; node $m\monde.mjs "$d\n300" 300 4096; $b = Nuage $pt "$d\n300" $true; New-Item -ItemType Directory "$d\pc" | Out-Null; & $t\mesure.exe $exe $u "$d\pc" recevoir 1 | Out-Null
foreach ($s in '', 'cng', '', 'cng', '', 'cng') { $env:SHA = $s; curl.exe -s "$u/regle?delai=50" --ssl-no-revoke | Out-Null; "- $s"; & $t\mesure.exe $exe $u "$d\pc" envoyer; "requêtes $(curl.exe -s "$u/compte" --ssl-no-revoke)" }

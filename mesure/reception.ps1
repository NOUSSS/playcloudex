. $PSScriptRoot\commun.ps1
$pt = 21778; $u = "https://cloud.essai.test:$pt"; node $m\monde.mjs "$d\m300" 300 4096; $b = Nuage $pt "$d\m300" $true; $pc = "$d\pc"
function Recevoir($g, $vide, $sha) { if ($vide) { Remove-Item $pc -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $pc | Out-Null }; $env:SHA = $sha; curl.exe -s "$u/regle?delai=50" --ssl-no-revoke | Out-Null; & $t\mesure.exe $exe $u $pc recevoir $g | Select-String 'Analyser|Recuperer|mise en|TOTAL|ERREUR'; "requêtes $(curl.exe -s "$u/compte" --ssl-no-revoke)" }
Titre '300 régions, PC vide, 50 ms, HTTPS'; 1..5 | ForEach-Object { "- main $_"; Recevoir 1 $true ''; "- essai SHA256Cng $_"; Recevoir 1 $true 'cng' }
Titre 'rien de changé'; Recevoir 1 $false ''
Titre '10 % changé, puis retour'; foreach ($g in 3, 1, 3, 1, 3, 1) { "- main, vers $g"; Recevoir $g $false '' }; foreach ($g in 3, 1, 3, 1, 3, 1) { "- cng, vers $g"; Recevoir $g $false 'cng' }
Titre 'sans index : tout relire'; foreach ($s in '', 'cng', '', 'cng', '', 'cng') { Remove-Item "$pc\etat\index.json"; $env:SHA = $s; "- $s"; & $t\mesure.exe $exe $u $pc analyser }
Titre 'Defender allumé, PC vide'; Defender $true; 1..3 | ForEach-Object { Recevoir 1 $true '' }

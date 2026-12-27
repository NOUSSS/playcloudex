# De « Héberger » à l'adresse prête, sans le démarrage du jeu.
. $PSScriptRoot\box.ps1
$pub = '203.0.113.5'; New-NetIPAddress -InterfaceIndex $i.InterfaceIndex -IPAddress $pub -PrefixLength 32 -SkipAsSource $true -PolicyStore ActiveStore | Out-Null; Start-Sleep 4
foreach ($v in 'avant', 'apres') { Copy-Item "$t\parcours.exe" "$t\p-$v"
  foreach ($x in "$t\p-$v\parcours.exe", "$t\p-$v\app\java\bin\java.exe") { New-NetFirewallRule -DisplayName "essai $x" -Direction Inbound -Program $x -Action Allow -Profile Any | Out-Null } }
function Un($v, $regle, $main, $fois, $titre) { 1..$fois | ForEach-Object { $s = & "$t\p-$v\parcours.exe" "$t\p-$v\Cloudex.exe" $b $regle $main $pub "$v $titre"; if ($_ -eq 1) { $s } else { $s | Select-String 'RESULTAT|RESTE|ECHEC' } } }
$muette = "{'ssdp':false,'pcp':false,'pmp':false}"
foreach ($v in 'avant', 'apres') { "=== $v"
  Un $v $muette oui 5 "muette, port ouvert à la main"
  Un $v "{}" non 3 "répond vite"
  foreach ($s in 3, 8) { Un $v "{'rssdp':$s,'pcp':false,'pmp':false}" non 2 "UPnP en $s s" }
  Un $v $muette non 1 "muette, port fermé"
}
exit 0

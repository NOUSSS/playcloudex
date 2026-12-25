. $PSScriptRoot\box.ps1
foreach ($s in 0, 3, 8) { "=== objet de Windows, box qui répond à la recherche après $s s"; & $t\banc.exe $t\avant.exe $b windows "{'rssdp':$s}" 2 - }
"=== objet de Windows, box muette"; & $t\banc.exe $t\avant.exe $b windows "{'ssdp':false}" 1 -
foreach ($v in 'avant', 'commit1') {
  "=== $v"
  & $t\banc.exe $t\$v.exe $b ouvrir "{}" 3 "$v vite"
  & $t\banc.exe $t\$v.exe $b ouvrir "{'ssdp':false,'pcp':false,'pmp':false}" 2 "$v muette"
  foreach ($s in 3, 8) { & $t\banc.exe $t\$v.exe $b ouvrir "{'rssdp':$s,'pcp':false,'pmp':false}" 2 "$v UPnP seul, $s s" }
  foreach ($s in 3, 8) { & $t\banc.exe $t\$v.exe $b ouvrir "{'ssdp':false,'pmp':false,'rpmp':$s}" 2 "$v PCP seul, $s s" }
}
exit 0

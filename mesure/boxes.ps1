. $PSScriptRoot\box.ps1
foreach ($v in 'avant', 'apres') { "=== $v"
  & $t\banc.exe $t\$v.exe $b ouvrir "{}" 5 "$v répond vite"
  & $t\banc.exe $t\$v.exe $b ouvrir "{'ssdp':false,'pcp':false,'pmp':false}" 5 "$v muette"
  foreach ($s in 3, 8) { & $t\banc.exe $t\$v.exe $b ouvrir "{'rssdp':$s,'pcp':false,'pmp':false}" 3 "$v UPnP seul, répond en $s s" }
  & $t\banc.exe $t\$v.exe $b ouvrir "{'ssdp':false,'pmp':false,'rpmp':3}" 3 "$v PCP seul, répond en 3 s"
  & $t\banc.exe $t\$v.exe $b ouvrir "{'refus':true,'pcp':false,'pmp':false}" 1 "$v UPnP qui refuse"
  & $t\banc.exe $t\$v.exe $b ouvrir "{'rssdp':3,'pcp':false,'pmp':false,'deja':{'TCP 25601':['192.168.1.50',25565,'autre']}}" 1 "$v lente 3 s, port pris"
}
exit 0

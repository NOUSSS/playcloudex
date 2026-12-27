# L'objet UPnP de Windows : quelle attente, quelle route lui faut-il ?
. $PSScriptRoot\box.ps1
if ($env:QUOI -match 'route') { foreach ($p in '0.0.0.0/1', '128.0.0.0/1') { Remove-NetRoute -DestinationPrefix $p -InterfaceIndex $r.InterfaceIndex -Confirm:$false }; Remove-NetRoute -DestinationPrefix 0.0.0.0/0 -InterfaceIndex $r.InterfaceIndex -Confirm:$false }
Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Format-Table InterfaceAlias, NextHop, RouteMetric | Out-String
foreach ($m in 'windows', 'windows-join', 'windows-mta', 'windows-join') { "=== $m"; & $t\banc.exe $t\avant.exe $b $m "{'rssdp':0}" 1 - }
"=== windows-join, box muette"; & $t\banc.exe $t\avant.exe $b windows-join "{'ssdp':false}" 1 -
"=== PowerShell 5"; powershell -NoProfile -Command "`$n = New-Object -ComObject HNetCfg.NATUPnP; foreach (`$i in 1..6) { `$c = `$n.StaticPortMappingCollection; if (`$c) { 'la, ' + `$c.Count; break }; [Threading.Thread]::CurrentThread.Join(2000) | Out-Null }; 'fin'"
curl.exe -s "$b/etat"; ''
if ($env:QUOI -match 'route') { New-NetRoute -DestinationPrefix 0.0.0.0/0 -NextHop $r.NextHop -InterfaceIndex $r.InterfaceIndex -RouteMetric 0 -PolicyStore ActiveStore | Out-Null; foreach ($p in '0.0.0.0/1', '128.0.0.0/1') { New-NetRoute -DestinationPrefix $p -NextHop $r.NextHop -InterfaceIndex $r.InterfaceIndex -RouteMetric 1 -PolicyStore ActiveStore | Out-Null } }
exit 0

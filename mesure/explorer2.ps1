# Que faut-il à l'objet UPnP de Windows pour voir la fausse box ?
$k = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\CurrentVersion\NetworkList\Signatures\010103000F0000F0010000000F0000F0C967A3643C3AD745950DA7859209176EF5B87C875FA20DF21951640E807D7C24'
if ($env:QUOI -match 'prive') { New-Item $k -Force | Out-Null; New-ItemProperty $k Category -Value 1 -PropertyType DWord -Force | Out-Null }
. $PSScriptRoot\box.ps1
if ($env:QUOI -match 'pare') { Set-NetFirewallProfile -All -Enabled False; try { Get-NetFirewallHyperVVMSetting | Set-NetFirewallHyperVVMSetting -Enabled False } catch { "$_" } }
Get-NetFirewallProfile | Format-Table Name, Enabled, AllowUnicastResponseToMulticast | Out-String
Get-NetConnectionProfile | Format-Table InterfaceAlias, NetworkCategory | Out-String
Restart-Service SSDPSRV -Force; Start-Sleep 2
pktmon filter remove; pktmon filter add -p 1900; pktmon start --capture --pkt-size 0 --file-name "$t\p.etl" | Out-Null
foreach ($s in 0, 0, 3) { "=== après $s s"; & $t\banc.exe $t\avant.exe $b windows "{'rssdp':$s}" 1 - }
pktmon stop | Out-Null; pktmon etl2txt "$t\p.etl" --out "$t\p.txt" | Out-Null
Select-String -Path "$t\p.txt" -Pattern '1900' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique -First 60
"=== UPnPDeviceFinder"
$f = New-Object -ComObject UPnP.UPnPDeviceFinder; foreach ($ty in 'urn:schemas-upnp-org:device:InternetGatewayDevice:1', 'upnp:rootdevice') { $c = Get-Date; $l = $f.FindByType($ty, 0); "$ty : $($l.Count) en $(((Get-Date) - $c).TotalSeconds) s"; $l | ForEach-Object { "  $($_.FriendlyName)" } }
(curl.exe -s "$b/etat")
exit 0

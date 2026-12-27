# L'objet UPnP de Windows ne cherche que si Windows a noté une box UPnP (IGD_UPnP_Available) : qui le note, et que fait-il alors ?
. $PSScriptRoot\box.ps1
$k = 'HKLM:\SYSTEM\CurrentControlSet\Control\Network\SharedAccessConnection'
function Cle($q) { "--- $q"; Get-ItemProperty $k | Select-Object * -ExcludeProperty PS* | Format-List | Out-String }
Cle 'avant'
"=== tel quel"; & $t\banc.exe $t\avant.exe $b windows "{'rssdp':0}" 1 -; Cle 'après'
"--- fichiers qui citent la clé"; foreach ($f in 'netman', 'ssdpsrv', 'ipnathlp', 'iphlpsvc', 'netshell', 'upnp', 'ssdpapi', 'netprofmsvc', 'netcfgx', 'nlasvc', 'hnetcfg', 'hnetcfgclient', 'hnetmon', 'fdssdp') { $p = "$env:windir\System32\$f.dll"; if ((Test-Path $p) -and [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($p)) -match 'IGD_UPnP_Available' -or ((Test-Path $p) -and [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($p)[1..9999999]) -match 'IGD_UPnP_Available')) { "  $f" } }
if ($env:QUOI -eq 'netman') { Start-Service netman; Start-Sleep 5; Cle 'netman lancé'; "=== netman"; & $t\banc.exe $t\avant.exe $b windows "{'rssdp':0}" 1 -; Cle 'après' }
else { New-ItemProperty $k IGD_UPnP_Available -Value 1 -PropertyType DWord -Force | Out-Null; foreach ($m in 'windows', 'windows-join') { foreach ($s in 0, 3, 8) { "=== noté, $m, $s s"; & $t\banc.exe $t\avant.exe $b $m "{'rssdp':$s}" 1 - } }; Cle 'après' }
exit 0

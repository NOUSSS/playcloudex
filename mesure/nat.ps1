# L'objet de Windows remplacé par un faux du même nom, pour cet utilisateur : quand trouve-t-il la box, et ouvre-t-il une seule fois ?
. $PSScriptRoot\box.ps1
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe /nologo /codebase "$t\FauxNat.dll"
$k = 'HKCU:\Software\Classes\HNetCfg.NATUPnP\CLSID'; New-Item $k -Force | Out-Null; Set-Item $k '{6B1F0C52-7D7E-4B7B-9B57-3A0E3C1D9A11}'
"type : $([Type]::GetTypeFromProgID('HNetCfg.NATUPnP').GUID)"; $env:NAT_JOURNAL = "$t\nat.txt"
function Un($v, $delai, $regle, $fois, $titre) { Remove-Item $env:NAT_JOURNAL -ErrorAction SilentlyContinue; $env:NAT_DELAI = $delai; & $t\banc.exe $t\$v.exe $b ouvrir $regle $fois "$v $titre"; $n = if (Test-Path $env:NAT_JOURNAL) { (Get-Content $env:NAT_JOURNAL) -join ', ' } else { 'rien' }; "   Windows a fait ($fois fois) : $n" }
$muette = "{'ssdp':false,'pcp':false,'pmp':false}"
foreach ($v in 'avant', 'apres') { "=== $v"
  foreach ($s in 0, 3, 7, 8) { Un $v "$s" $muette 3 "vue par Windows seul en $s s" }
  Un $v '0' "{}" 3 "répond vite, Windows aussi"
  Un $v '0' "{'ssdp':false,'pmp':false}" 2 "PCP seul, Windows aussi"
  Un $v '3' "{'rssdp':3,'pcp':false,'pmp':false}" 2 "UPnP en 3 s, Windows aussi"
  Un $v '' $muette 2 "muette partout"
}
exit 0

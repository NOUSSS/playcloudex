. $PSScriptRoot\commun.ps1
$ph = 21777; $pt = 21778; $u = "https://cloud.essai.test:$pt"
Titre 'WPAD'; node $m\monde.mjs "$d\m20" 60 512; $a = Nuage $ph "$d\m20" $false; $b = Nuage $pt "$d\m20" $true
foreach ($w in $false, $true) { Wpad $w; 1..5 | ForEach-Object { "-- essai $_"; & $t\micro.exe $exe proxy "http://cloud.essai.test:$ph/liste" } }
Titre 'WPAD, nom wpad jamais répondu (NRPT vers une adresse muette)'; $i = (Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Select-Object -First 1).InterfaceIndex; Add-DnsClientNrptRule -Namespace '.maison.test' -NameServers 192.0.2.1; Set-DnsClient -InterfaceIndex $i -ConnectionSpecificSuffix 'maison.test'; Clear-DnsClientCache
1..3 | ForEach-Object { "-- essai $_"; & $t\micro.exe $exe proxy "http://cloud.essai.test:$ph/liste" }; Get-DnsClientNrptRule | Remove-DnsClientNrptRule -Force; Set-DnsClient -InterfaceIndex $i -ConnectionSpecificSuffix ''; Wpad $false
Titre 'connexions, 50 ms par réponse, HTTPS'; curl.exe -s "$u/regle?delai=50" --ssl-no-revoke; & $t\micro.exe $exe connexions $u
Titre 'WinDivert'; Invoke-WebRequest 'https://github.com/basil00/WinDivert/releases/download/v2.2.2/WinDivert-2.2.2-A.zip' -OutFile "$t\wd.zip"; Expand-Archive "$t\wd.zip" "$t\wd"; Get-ChildItem "$t\wd\WinDivert-2.2.2-A\x64" | ForEach-Object { "$($_.Name) $((Get-AuthenticodeSignature $_.FullName).Status) $((Get-FileHash $_.FullName).Hash)" }; Copy-Item "$t\wd\WinDivert-2.2.2-A\x64\WinDivert*" $t
curl.exe -s "$u/regle?delai=0" --ssl-no-revoke
Titre 'debit local sans retard'; & $t\micro.exe $exe debit "http://cloud.essai.test:$ph" 25
$x = Start-Process "$t\retard.exe" "`"tcp.DstPort == $ph or tcp.SrcPort == $ph or tcp.DstPort == $pt or tcp.SrcPort == $pt`"", 25 -PassThru -NoNewWindow -WorkingDirectory $t; Start-Sleep 3
Titre 'debit local, vrai aller-retour de 50 ms'; & $t\micro.exe $exe debit "http://cloud.essai.test:$ph" 25; Titre 'connexions, vrai aller-retour de 50 ms, HTTPS'; & $t\micro.exe $exe connexions $u; Stop-Process $x -ErrorAction SilentlyContinue
Titre 'debit Internet (site public de mesure de Cloudflare)'; & $t\micro.exe $exe debit 'https://speed.cloudflare.com' 10
$x = Start-Process "$t\retard.exe" '"tcp.DstPort == 443 or tcp.SrcPort == 443"', 25 -PassThru -NoNewWindow -WorkingDirectory $t; Start-Sleep 3
Titre 'debit Internet, 50 ms de plus'; & $t\micro.exe $exe debit 'https://speed.cloudflare.com' 10; Stop-Process $x -ErrorAction SilentlyContinue

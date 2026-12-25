param([string]$W, [string]$Net)
$ErrorActionPreference = 'Stop'
$ici = $PSScriptRoot; $net48 = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
foreach ($v in 'neuf', 'ancien') {
    & "$net48\csc.exe" /nologo /codepage:65001 /langversion:5 /r:System.Web.Extensions.dll "/out:$W\$v\win.exe" "$ici\win.cs" "$ici\..\app\src\tests\essai-commun.cs"
    if ($LASTEXITCODE) { throw 'win.cs ne compile pas' }
}
# Certificat de « localhost », reconnu par cette machine jetable.
$cert = New-SelfSignedCertificate -DnsName localhost -CertStoreLocation Cert:\LocalMachine\My
$env:PFX = "$W\essai.pfx"
Export-PfxCertificate -Cert $cert -FilePath $env:PFX -Password (ConvertTo-SecureString essai -AsPlainText -Force) | Out-Null
Export-Certificate -Cert $cert -FilePath "$W\essai.cer" | Out-Null
Import-Certificate "$W\essai.cer" -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
node "$ici\monde.mjs" "$W\cloud\objets" .gz "$W\liste.txt" 40 300000

$fig = 'mode=milieu&objets={0}&apres=20'
$cas = @(
    @('neuf', '1 figée', ($fig -f 1)), @('neuf', '1 figée (2)', ($fig -f 1)), @('neuf', '1 figée (3)', ($fig -f 1)), @('ancien', '1 figée', ($fig -f 1)),
    @('neuf', '8 figées', ($fig -f 8)), @('neuf', '8 figées (2)', ($fig -f 8)), @('ancien', '8 figées', ($fig -f 8)), @('neuf', '8 figées deux fois', (($fig -f 8) + '&fois=2')),
    @('neuf', '1 figée dès la première demande', 'mode=premier&objets=1&apres=1'),
    @('neuf', 'panne 30 s', 'tombe=20&duree=30000'), @('neuf', 'panne 30 s (2)', 'tombe=20&duree=30000'), @('ancien', 'panne 30 s', 'tombe=20&duree=30000'),
    @('neuf', 'cloud mort', 'tombe=20&duree=900000'), @('ancien', 'cloud mort', 'tombe=20&duree=900000'),
    @('neuf', 'ligne soudain lente (30 s par réponse)', 'tard=20&tardms=30000'), @('ancien', 'ligne soudain lente (30 s par réponse)', 'tard=20&tardms=30000'))
$env:NODE_NO_WARNINGS = '1'
function Lancer($v, $nom, $url, $liste, $pause, $i) {
    $psi = [Diagnostics.ProcessStartInfo]::new("$W\$v\win.exe"); $psi.UseShellExecute = $false
    foreach ($x in "$W\$v\Cloudex.exe", $url, $liste, "$W\pc-$i", "$v | $nom", "$pause") { $psi.ArgumentList.Add($x) }
    [Diagnostics.Process]::Start($psi)
}
Write-Host '== Sans panne, seul'
$n = Start-Process node "`"$ici\faux.mjs`" 21999 `"$W\cloud`"" -PassThru -NoNewWindow; Start-Sleep 3
foreach ($k in 1..5) { foreach ($v in 'neuf', 'ancien') { (Lancer $v "sans panne ($k)" 'https://localhost:21999' "$W\liste.txt" 0 "s$k$v").WaitForExit() } }
Write-Host '== HTTPS en local, vrais délais, tous ensemble'
$noeuds = @($n); $p = @(); $i = 0
foreach ($c in $cas) { $i++; $noeuds += Start-Process node "`"$ici\faux.mjs`" $(22000 + $i) `"$W\cloud`" `"$($c[2])`"" -PassThru -NoNewWindow }
Start-Sleep 5; $i = 0
foreach ($c in $cas) { $i++; $p += Lancer $c[0] $c[1] "https://localhost:$(22000 + $i)" "$W\liste.txt" 0 $i }
$p | ForEach-Object { if (-not $_.WaitForExit(400000)) { Write-Host 'TROP LONG'; $_.Kill() } }
$noeuds | Stop-Process -Force

Write-Host '== Vrai Internet (HTTPS de GitHub), vraie coupure'
[Net.Dns]::GetHostAddresses('raw.githubusercontent.com') | ForEach-Object { "$_" }
Get-NetAdapter | Format-Table Name, Status, InterfaceDescription | Out-String | Write-Host
function Coupure($nom, $couper, $retablir, $duree) {
    Write-Host "-- $nom, $duree s"
    $p = @(); foreach ($v in 'neuf', 'ancien') { $p += Lancer $v $nom $Net "$ici\net\liste.txt" 1500 "$nom-$v" }
    # Le rétablissement part d'abord, dans son propre processus : il aura lieu quoi qu'il arrive.
    $s = Start-Process pwsh "-NoProfile -Command `"Start-Sleep $($duree + 4); $retablir`"" -PassThru -NoNewWindow
    Start-Sleep 4; Invoke-Expression $couper | Out-Null; Write-Host '   coupé'
    $s.WaitForExit(); Write-Host '   rétabli'
    $p | ForEach-Object { if (-not $_.WaitForExit(240000)) { Write-Host 'TROP LONG'; $_.Kill() } }
    Start-Sleep 5
}
$passe = (Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1).NextHop
# Un voisin qui n'existe pas, sur la carte virtuelle : plus rien ne répond, aucune erreur (Azure transmettrait par la vraie).
$virt = Get-NetIPAddress -AddressFamily IPv4 -InterfaceAlias 'vEthernet (nat)'
$mort = $virt.IPAddress -replace '\.\d+$', '.250'; Write-Host "voisin mort $mort"
Coupure 'trou noir' "route add 185.199.108.0 mask 255.255.252.0 $mort metric 1" 'route delete 185.199.108.0' 30
Coupure 'trou noir long' "route add 185.199.108.0 mask 255.255.252.0 $mort metric 1" 'route delete 185.199.108.0' 100
Coupure 'pare-feu' "foreach (`$v in 'neuf','ancien') { netsh advfirewall firewall add rule name=essai dir=out action=block program=$W\`$v\win.exe }" 'netsh advfirewall firewall delete rule name=essai' 30
Coupure 'cartes coupees' 'Get-NetAdapter | Disable-NetAdapter -Confirm:$false' 'Get-NetAdapter -IncludeHidden:$false | Enable-NetAdapter -Confirm:$false' 45

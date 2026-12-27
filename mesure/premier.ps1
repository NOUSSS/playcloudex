# Machine jetable de GitHub : fabrique l'appli d'avant (Nuage.cs de main) et d'après, puis compare.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$r = (Resolve-Path "$PSScriptRoot\..").Path; $t = $env:RUNNER_TEMP; $base = 'bf2153c'
New-Item -ItemType Directory -Force "$t\ecrans" | Out-Null
function Titre($x) { Write-Host "`n=== $x" }
Copy-Item "$r\app\src\Nuage.cs" "$t\Nuage.apres.cs"
foreach ($v in 'avant', 'apres') {
    if ($v -eq 'avant') { git -C $r checkout -q $base -- app/src/Nuage.cs } else { Copy-Item "$t\Nuage.apres.cs" "$r\app\src\Nuage.cs" }
    if ($LASTEXITCODE) { throw 'git' }
    & "$r\app\src\publier-github.ps1" -Sortie "$t\$v" | Out-Null
    Expand-Archive "$t\$v\Cloudex.zip" "$t\pc-$v"
}
$o = Get-CimInstance Win32_OperatingSystem; Write-Host "$($o.Caption) $($o.Version), .NET $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release)"
$cle = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
if (-not ("HKLM:\SOFTWARE\WOW6432Node\$cle", "HKLM:\SOFTWARE\$cle" | Where-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).pv })) {
    Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile "$t\wv.exe"; $s = Get-AuthenticodeSignature "$t\wv.exe"
    if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'signature' }
    Start-Process "$t\wv.exe" '/silent', '/install' -Wait; Write-Host 'WebView2 installé'
}
Titre 'La vraie appli, « Héberger » (--auto), vrai Worker local'
foreach ($v in 'avant', 'apres') { node "$r\mesure\premier.mjs" $r "$t\pc-$v\Cloudex" $v "$t\ecrans" 900 1000 1500 5000 }
Titre 'Une erreur très longue, lue par Nuage.Lire (.NET Framework)'
foreach ($v in 'avant', 'apres') { powershell -NoProfile -File "$r\mesure\longue.ps1" "$t\pc-$v\Cloudex\Cloudex.exe" $v }
$ErrorActionPreference = 'Continue'
foreach ($v in 'avant', 'apres') {
    Titre "essais-windows.ps1, exe $v"
    try { & "$r\app\src\tests\essais-windows.ps1" -Zip "$t\$v\Cloudex.zip" -Travail "$t\essais-$v" *>&1 | Out-File "$t\ecrans\essais-$v.txt"; $fin = 'tous réussis' } catch { $fin = "$_" }
    Get-Content "$t\ecrans\essais-$v.txt" | Select-String 'ECHEC|réussis|1 500|== essai' | ForEach-Object { Write-Host $_.Line }
    Write-Host "Fin ($v) : $fin"
}
exit 0

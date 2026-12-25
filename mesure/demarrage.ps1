. $PSScriptRoot\commun.ps1
$cle = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
if (-not ("HKLM:\SOFTWARE\WOW6432Node\$cle", "HKLM:\SOFTWARE\$cle" | Where-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).pv })) { Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile "$t\wv.exe"; $s = Get-AuthenticodeSignature "$t\wv.exe"; if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'signature' }; Start-Process "$t\wv.exe" '/silent', '/install' -Wait; 'WebView2 installé' }
$r = Split-Path $m; $pc = "$d\pc"; New-Item -ItemType Directory "$pc\app" -Force | Out-Null; Copy-Item $exe $pc; Copy-Item "$r\app\bin", "$r\app\ui" "$pc\app" -Recurse
$env:DETAIL = '1'
Titre 'apercu'; node $m\demarrage.mjs $t $pc 'premier lancement' 1 apercu; node $m\demarrage.mjs $t $pc 'apercu' 7 apercu
Titre 'site, sans WPAD'; Wpad $false; node $m\demarrage.mjs $t $pc 'site' 7 site
Titre 'site, avec WPAD'; Wpad $true; node $m\demarrage.mjs $t $pc 'site, WPAD' 5 site; Wpad $false
Titre 'ProfileOptimization (essai)'; $src = "$r\app\src\Cloudex.cs"; $avant = [IO.File]::ReadAllText($src)
[IO.File]::WriteAllText($src, $avant.Replace('var args = LienCloudex.SeulLeLien(Environment.GetCommandLineArgs());', 'System.Runtime.ProfileOptimization.SetProfileRoot(AppDomain.CurrentDomain.BaseDirectory); System.Runtime.ProfileOptimization.StartProfile("demarrage.jit"); var args = LienCloudex.SeulLeLien(Environment.GetCommandLineArgs());'), (New-Object Text.UTF8Encoding $true))
powershell -File "$r\app\src\compiler.ps1" -Sortie "$pc\Cloudex.exe"; node $m\demarrage.mjs $t $pc 'site, profil (rodage)' 2 site; node $m\demarrage.mjs $t $pc 'site, profil' 7 site; Get-ChildItem $pc -File | ForEach-Object { "$($_.Name) $($_.Length)" }
Titre 'ngen (essai)'; Copy-Item $exe $pc -Force; & C:\Windows\Microsoft.NET\Framework64\v4.0.30319\ngen.exe install "$pc\Cloudex.exe" /nologo /silent; node $m\demarrage.mjs $t $pc 'site, ngen' 7 site
Titre 'journal'; Get-Content "$pc\app\journal-appli.txt" -Tail 12

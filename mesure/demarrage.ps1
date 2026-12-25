. $PSScriptRoot\commun.ps1
$cle = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
if (-not ("HKLM:\SOFTWARE\WOW6432Node\$cle", "HKLM:\SOFTWARE\$cle" | Where-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).pv })) { Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile "$t\wv.exe"; $s = Get-AuthenticodeSignature "$t\wv.exe"; if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'signature' }; Start-Process "$t\wv.exe" '/silent', '/install' -Wait; 'WebView2 installé' }
$r = Split-Path $m; $pc = "$d\pc"; New-Item -ItemType Directory "$pc\app" -Force | Out-Null; Copy-Item $exe $pc; Copy-Item "$r\app\bin", "$r\app\ui" "$pc\app" -Recurse

Remove-MpPreference -ExclusionPath 'C:\', 'D:\'; Defender $true; Wpad $true; node $m\demarrage.mjs $t $pc 'rodage' 2 site
foreach ($k in 'surveillé', 'exclu', 'surveillé', 'exclu') { if ($k -eq 'exclu') { Add-MpPreference -ExclusionPath $pc } else { Remove-MpPreference -ExclusionPath $pc }; Start-Sleep 5; node $m\demarrage.mjs $t $pc "site, $k" 5 site }
Titre 'profil WebView2 neuf (première ouverture), Defender allumé'; Remove-MpPreference -ExclusionPath $pc
1..6 | ForEach-Object { Remove-Item "$pc\app\webview2" -Recurse -Force -ErrorAction SilentlyContinue; node $m\demarrage.mjs $t $pc "profil neuf $_" 1 site }
Titre 'exe jamais vu (juste mis à jour), Defender allumé'
1..5 | ForEach-Object { $o = [IO.File]::ReadAllBytes($exe); [IO.File]::WriteAllBytes("$pc\Cloudex.exe", $o + [Text.Encoding]::ASCII.GetBytes([Guid]::NewGuid())); node $m\demarrage.mjs $t $pc "exe neuf $_" 1 site }

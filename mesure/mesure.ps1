$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$racine = (Resolve-Path "$PSScriptRoot\..").Path
$d = 'C:\mesure'; New-Item -ItemType Directory -Force $d | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$w = '1.0.4258.31'; Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$w/microsoft.web.webview2.$w.nupkg" -OutFile "$d\wv.zip" -UseBasicParsing
if ((Get-FileHash "$d\wv.zip").Hash -ne '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9') { throw 'webview2' }
[IO.Compression.ZipFile]::ExtractToDirectory("$d\wv.zip", "$d\wv")
New-Item -ItemType Directory -Force "$racine\app\bin" | Out-Null
Copy-Item "$d\wv\lib\net462\*.dll" "$racine\app\bin"
& "$racine\app\src\compiler.ps1" -Sortie "$d\apres.exe"; if ($LASTEXITCODE) { throw 'compilation' }
git -C $racine checkout -q 52d430a -- app/src/Palworld.cs
& "$racine\app\src\compiler.ps1" -Sortie "$d\avant.exe"; if ($LASTEXITCODE) { throw 'compilation' }
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 "/out:$d\reel.exe" "$PSScriptRoot\reel.cs"
Copy-Item "$racine\app\bin\*.dll" $d
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
function Passe($v, $titre) { Copy-Item -Force "$d\$v.exe" "$d\Cloudex.exe"; Write-Host "== $v, $titre"; & "$d\reel.exe" | Write-Host }
Passe apres 'premiere installation'
$m = "$d\app\palserver\steamapps\appmanifest_2394010.acf"
Get-Content $m | Select-String 'buildid|StateFlags' | Write-Host
Passe avant 'chauffe'
foreach ($i in 1..7) { Passe avant 'deja a jour'; Passe apres 'deja a jour' }
$bon = [IO.File]::ReadAllText($m)
foreach ($v in 'avant', 'apres') {
    [IO.File]::WriteAllText($m, ($bon -replace '("buildid"\s*)"\d+"', '$1"1"'))
    Passe $v 'version trop vieille au manifeste'
    Get-Content $m | Select-String 'buildid|StateFlags' | Write-Host
    [IO.File]::WriteAllText($m, $bon)
}
Set-NetFirewallProfile -All -Enabled True
New-NetFirewallRule -DisplayName essai -Direction Outbound -Program "$d\reel.exe" -Action Block | Out-Null
foreach ($i in 1..3) { Passe avant 'pare-feu : appli bloquee'; Passe apres 'pare-feu : appli bloquee' }
Remove-NetFirewallRule -DisplayName essai
Add-Content C:\Windows\System32\drivers\etc\hosts "`r`n10.255.255.1 api.steampowered.com"
foreach ($i in 1..3) { Passe avant 'annuaire muet'; Passe apres 'annuaire muet' }
Get-Process steamcmd -ErrorAction SilentlyContinue | Write-Host

# Les essai-*.cs qui touchent au disque comme seul Windows le fait (compression de NTFS, chemins en « \ », gzip de .NET),
# sur l'appli qui va sortir. Les mêmes tournent sous mono (essais-mono.sh), sans ces cas-là. Lancé par version.yml.
#   pwsh -File essais-windows.ps1 -Zip <Cloudex.zip> -Travail <dossier>
param([Parameter(Mandatory = $true)][string]$Zip, [Parameter(Mandatory = $true)][string]$Travail)
$ErrorActionPreference = 'Stop'
# csc perd des dossiers dans un chemin qui mélange « / » et « \ ».
$Travail = [IO.Path]::GetFullPath($Travail)
$net = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$worker = ([Uri](Resolve-Path "$PSScriptRoot/../worker/cloudex-serveurs.js").Path).AbsoluteUri
$charger = ([Uri](Resolve-Path "$PSScriptRoot/wasm-loader.mjs").Path).AbsoluteUri
Expand-Archive $Zip "$Travail/zip"
$exe = (Get-ChildItem "$Travail/zip" -Recurse -Filter Cloudex.exe)[0].FullName
New-Item "$Travail/reception/objets" -ItemType Directory -Force | Out-Null

$faux = @(
    Start-Process node "`"$PSScriptRoot/essai-reception.mjs`" 20001 `"$Travail/reception/objets`"" -PassThru -NoNewWindow
    Start-Process node "--import $charger `"$PSScriptRoot/worker-local.mjs`" 20002 $worker" -PassThru -NoNewWindow
)
$rates = @()
try {
    foreach ($port in 20001, 20002) {
        for ($i = 0; -not (Test-Connection 127.0.0.1 -TcpPort $port -Quiet); $i++) {
            if ($i -eq 100) { throw "personne sur le port $port" }
            Start-Sleep -Milliseconds 200
        }
    }
    foreach ($essai in @('optimisation'), @('plantage'), @('reception', 20001, "$Travail\reception"), @('envoi-difference', 20002, "$Travail\envoi")) {
        $nom, $arguments = $essai
        $dossier = "$Travail\$nom-exe"
        New-Item $dossier -ItemType Directory -Force | Out-Null
        Copy-Item $exe $dossier
        Write-Host "== essai-$nom (Windows)"
        & "$net\csc.exe" /nologo /codepage:65001 /langversion:5 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/out:$dossier\essai-$nom.exe" "$PSScriptRoot\essai-$nom.cs" "$PSScriptRoot\essai-commun.cs"
        if ($LASTEXITCODE) { throw "essai-$nom ne compile pas" }
        & "$dossier\essai-$nom.exe" "$dossier\Cloudex.exe" @arguments
        if ($LASTEXITCODE) { $rates += $nom }
    }
}
finally { $faux | Stop-Process -Force -ErrorAction SilentlyContinue }
# Cloudex.exe ouvert dans son zip, comme l'Explorateur le fait : lui seul est sorti, il s'installe et s'ouvre.
Write-Host '== Cloudex.exe ouvert sans dézipper (Windows)'
$recus = "$env:USERPROFILE\Downloads"; $sorti = "$env:TEMP\Temp1_Cloudex.zip\Cloudex"; $installe = "$env:USERPROFILE\Cloudex\Cloudex.exe"
New-Item $recus, $sorti -ItemType Directory -Force | Out-Null
Copy-Item $Zip "$recus\Cloudex.zip"; Copy-Item $exe $sorti
Set-Content -LiteralPath "$recus\Cloudex.zip" -Stream Zone.Identifier -Value "[ZoneTransfer]`nZoneId=3"   # venu d'Internet
Start-Process "$sorti\Cloudex.exe"
for ($i = 0; -not ($ouvert = Get-Process Cloudex -ErrorAction SilentlyContinue | Where-Object Path -eq $installe); $i++) {
    if ($i -eq 300) { $rates += 'ouvert dans son zip'; break }
    Start-Sleep -Milliseconds 200
}
if ($ouvert) {
    Write-Host "OK    installé et ouvert en $([int]($i / 5)) s"
    if (-not (Test-Path "$([Environment]::GetFolderPath('Programs'))\Cloudex.lnk")) { $rates += 'raccourci du menu Démarrer' }
    if (Get-Item -LiteralPath $installe -Stream Zone.Identifier -ErrorAction SilentlyContinue) { $rates += 'Windows redemandera à chaque ouverture' }
    $ouvert | Stop-Process -Force
}
if ($rates) { throw "en échec : $($rates -join ', ')" }

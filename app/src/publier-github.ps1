# Fabrique une version de Cloudex pour GitHub (Versions.cs dit qui s'en sert) dans -Sortie :
#   Cloudex.zip   l'appli complète, Java compris, à télécharger et dézipper
#   maj.zip       la même sans Java, pour les mises à jour
#   version.json  numéro, étiquette, sha256 et taille de chaque fichier
# Lancé par .github/workflows/version.yml sur un runner Windows, dépôt tout juste cloné ; aucun secret.
# Java et WebView2 sont pris chez leurs éditeurs, à une version fixe vérifiée par son sha256 : pour en
# changer, changer les deux lignes ensemble.
param([Parameter(Mandatory = $true)][string]$Sortie)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path

$java = 'https://github.com/adoptium/temurin25-binaries/releases/download/jdk-25.0.4.1%2B1/OpenJDK25U-jre_x64_windows_hotspot_25.0.4.1_1.zip'
$javaSha = '4c95451cea98556def2c54f7782933f52a26d4a36bd85e1d59f0364464828b07'
$webview = 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4258.31/microsoft.web.webview2.1.0.4258.31.nupkg'
$webviewSha = '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9'

function Prendre([string]$url, [string]$sha, [string]$fichier) {
    for ($essai = 1; ; $essai++) {
        try { (New-Object Net.WebClient).DownloadFile($url, $fichier); break }
        catch { if ($essai -ge 4) { throw }; Start-Sleep -Seconds (3 * $essai) }
    }
    if ((Get-FileHash -LiteralPath $fichier -Algorithm SHA256).Hash -ne $sha) { throw "$url n'est pas le fichier attendu" }
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('cloudex-version-' + [Guid]::NewGuid().ToString('N'))
$dossier = Join-Path $tmp 'Cloudex'
New-Item -ItemType Directory -Force $dossier, (Join-Path $dossier 'app'), $Sortie, (Join-Path $racine 'app\bin') | Out-Null

Prendre $webview $webviewSha "$tmp\webview2.zip"
[IO.Compression.ZipFile]::ExtractToDirectory("$tmp\webview2.zip", "$tmp\webview2")
Copy-Item "$tmp\webview2\lib\net462\Microsoft.Web.WebView2.Core.dll", "$tmp\webview2\lib\net462\Microsoft.Web.WebView2.WinForms.dll", `
    "$tmp\webview2\runtimes\win-x64\native\WebView2Loader.dll" (Join-Path $racine 'app\bin')

$quand = [DateTime]::UtcNow
$version = $quand.ToString('yyyyMMddHHmm')
& (Join-Path $ici 'compiler.ps1') -Version $version -Sortie (Join-Path $dossier 'Cloudex.exe')
if ($LASTEXITCODE) { exit $LASTEXITCODE }

Copy-Item (Join-Path $racine 'LISEZ-MOI.txt') $dossier
Copy-Item (Join-Path $racine 'app\bin'), (Join-Path $racine 'app\ui') (Join-Path $dossier 'app') -Recurse
Prendre $java $javaSha "$tmp\java.zip"
[IO.Compression.ZipFile]::ExtractToDirectory("$tmp\java.zip", "$tmp\java")
Move-Item (Get-ChildItem "$tmp\java" -Directory | Select-Object -First 1).FullName (Join-Path $dossier 'app\java')

# Chemins comme dans MajAppli.Arbre : relatifs, séparés par « / » (dans les zips aussi).
$fichiers = [ordered]@{}
Get-ChildItem $dossier -Recurse -File | ForEach-Object {
    $relatif = $_.FullName.Substring($dossier.Length + 1) -replace '\\', '/'
    $fichiers[$relatif] = [ordered]@{ h = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLower(); t = $_.Length }
}
foreach ($f in 'Cloudex.exe', 'app/ui/index.html', 'app/java/bin/java.exe', 'app/bin/WebView2Loader.dll') {
    if (-not $fichiers.Contains($f)) { throw "il manque $f : pas de version" }
}
function Zipper([string]$nom, [string[]]$liste) {
    $chemin = Join-Path $Sortie $nom
    if (Test-Path $chemin) { Remove-Item $chemin }
    $zip = [IO.Compression.ZipFile]::Open($chemin, 'Create')
    try { foreach ($f in $liste) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $dossier $f), "Cloudex/$f", 'Optimal') | Out-Null } }
    finally { $zip.Dispose() }
}
Zipper 'maj.zip' @($fichiers.Keys | Where-Object { $_ -notlike 'app/java/*' })
# Le numéro déjà installé : une appli tout juste dézippée ne se remet pas à jour vers elle-même.
[IO.File]::WriteAllText((Join-Path $dossier 'app\version-appli.txt'), $version)
Zipper 'Cloudex.zip' (@($fichiers.Keys) + 'app/version-appli.txt')
$json = [ordered]@{ version = [long]$version; etiquette = 'v' + $quand.ToString('yyyy.MM.dd-HHmm'); fichiers = $fichiers } | ConvertTo-Json -Depth 5 -Compress
[IO.File]::WriteAllText((Join-Path $Sortie 'version.json'), $json)
Remove-Item -Recurse -Force $tmp
Get-ChildItem $Sortie | ForEach-Object { Write-Host ("{0} : {1:N1} Mo" -f $_.Name, ($_.Length / 1MB)) }
Write-Host "Version $version, $($fichiers.Count) fichiers."

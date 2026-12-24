# Publication de l'appli sans le PC de l'admin : lancé par .github/workflows/publier-appli.yml sur
# un runner Windows ou Linux (dépôt tout juste cloné, rien d'autre). Le dépôt n'a ni app\bin, ni Java :
# on les reprend tels quels de la version en ligne (mêmes octets, donc rien à renvoyer),
# puis compiler.ps1 -Publier compile l'exe et publie comme sur le PC de l'admin.
#   CLOUDEX_CLE_ADMIN : clé d'admin (secret GitHub), écrite le temps du job dans app\src\cle-admin.txt.
#   CLOUDEX_WORKER    : adresse du Worker des serveurs (secret GitHub : https://cloudex-serveurs.<compte>.workers.dev,
#                       ou tout app\connexion.txt). Un secret, pas une variable : le journal affiche les variables.
#   -Essai : compile seulement (PR), rien n'est publié.
param([switch]$Essai)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
$admin = $env:CLOUDEX_CLE_ADMIN
# Essai d'une PR sans les secrets (pas encore posés, ou PR d'un fork) : rien à télécharger, on saute
# sans échouer, sinon GitHub envoie un mail « run failed » au propriétaire à chaque envoi.
if ($Essai -and (-not $admin -or ([string]$env:CLOUDEX_WORKER) -notmatch 'https://')) {
    Write-Host "::warning::Essai sauté : secrets CLOUDEX_CLE_ADMIN ou CLOUDEX_WORKER absents (Settings > Secrets and variables > Actions)."
    exit 0
}
if (-not $admin) { throw "secret CLOUDEX_CLE_ADMIN absent (Settings > Secrets and variables > Actions) : rien n'est publié" }
# Le secret peut contenir tout app\connexion.txt (« url=… » et d'autres lignes) : seule l'adresse sert.
$url = $null
foreach ($ligne in ([string]$env:CLOUDEX_WORKER -split "`r?`n")) {
    $l = $ligne.Trim()
    if ($l -match '^url=(.+)$') { $l = $Matches[1].Trim() }
    if ($l -match '^https://[^\s]+$') { $url = $l; break }
}
if (-not $url) { throw "secret CLOUDEX_WORKER absent ou sans adresse https:// (Settings > Secrets and variables > Actions) : rien n'est publié" }
$url = $url.TrimEnd('/')
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$app = Join-Path $racine 'app'
$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $app 'connexion.txt'), "url=$url`r`n", $utf8)
[IO.File]::WriteAllText((Join-Path $ici 'cle-admin.txt'), $admin.Trim(), $utf8)

function Client {
    $c = New-Object System.Net.WebClient
    $c.Headers['X-Admin'] = $admin.Trim()
    $c.Headers['X-Salon'] = 'appli'
    $c.Encoding = [Text.Encoding]::UTF8
    return $c
}

# Ce que le dépôt n'a pas (même filtre que MajAppli.FichierInclus, côté app\bin, app\java).
function Repris([string]$chemin) {
    $c = $chemin.ToLowerInvariant()
    return $c.StartsWith('app/bin/') -or $c.StartsWith('app/java/')
}

$enLigne = (Client).DownloadString("$url/appli") | ConvertFrom-Json
if (-not $enLigne.version) { throw "le cloud ne donne pas la version en ligne : rien n'est publié" }
$fichiers = @($enLigne.fichiers.PSObject.Properties | Where-Object { Repris $_.Name })
Write-Host ("Version en ligne : " + $enLigne.version + ", " + $fichiers.Count + " fichiers repris (bin, Java).")
if ($fichiers.Count -eq 0) { throw "la version en ligne n'a ni app/bin ni Java : rien n'est publié" }

$sha = [Security.Cryptography.SHA256]::Create()
foreach ($f in $fichiers) {
    $relatif = $f.Name
    if ($relatif -match '(^|/)\.\.(/|$)|[:\\]') { throw "chemin refusé dans le manifeste : $relatif" }
    $hash = $f.Value.h
    $destination = Join-Path $racine $relatif
    [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
    $tentative = 0
    while ($true) {
        try {
            $gz = (Client).DownloadData("$url/objet/$hash")
            $entree = New-Object IO.MemoryStream(, $gz)
            $flux = New-Object IO.Compression.GZipStream($entree, [IO.Compression.CompressionMode]::Decompress)
            $sortie = New-Object IO.MemoryStream
            $flux.CopyTo($sortie)
            $flux.Dispose()
            $octets = $sortie.ToArray()
            $obtenu = -join ($sha.ComputeHash($octets) | ForEach-Object { $_.ToString('x2') })
            if ($obtenu -ne $hash) { throw "fichier abîmé : $relatif" }
            [IO.File]::WriteAllBytes($destination, $octets)
            break
        }
        catch {
            $tentative++
            if ($tentative -ge 4) { throw }
            Start-Sleep -Seconds (2 * $tentative)
        }
    }
}
Write-Host "Fichiers repris de la version en ligne."

if ($Essai) {
    & (Join-Path $ici 'compiler.ps1')
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    if (-not (Test-Path (Join-Path $racine 'Cloudex.exe'))) { throw "pas d'exe après la compilation" }
    Write-Host "Essai : l'appli se compile, rien n'est publié."
    exit 0
}
# Un numéro dans l'exe : le cloud qu'un pote a créé pour ses serveurs suit alors l'appli (Installation.cs, CloudEnRetard).
# Date de ce commit : publier deux fois le même donne le même exe.
$secondes = git -C $racine show -s --format=%ct HEAD
if ([string]$secondes -notmatch '^[0-9]+$') { throw "date du commit illisible : rien n'est publié" }
$version = [DateTimeOffset]::FromUnixTimeSeconds([long]$secondes).UtcDateTime.ToString('yyyyMMddHHmm')
& (Join-Path $ici 'compiler.ps1') -Publier -Version $version
exit $LASTEXITCODE

# Publication de l'appli sans le PC de l'admin : lancé par .github/workflows/publier-appli.yml sur
# une machine de GitHub (dépôt tout juste cloné, rien d'autre). Le dépôt n'a ni app\bin, ni Java :
# on les reprend tels quels de la version en ligne (mêmes octets, donc rien à renvoyer),
# puis compiler.ps1 -Publier compile l'exe et publie comme sur le PC de l'admin.
#   CLOUDEX_CLE_ADMIN : clé d'admin (secret GitHub), écrite le temps du job dans app\src\cle-admin.txt.
#   CLOUDEX_WORKER    : adresse du Worker des serveurs (secret GitHub : https://cloudex-serveurs.<compte>.workers.dev,
#                       ou tout app\connexion.txt). Un secret, pas une variable : le journal affiche les variables.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
$admin = $env:CLOUDEX_CLE_ADMIN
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

$cle = $admin.Trim()
function Client {
    $c = New-Object System.Net.WebClient
    $c.Headers['X-Admin'] = $cle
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

foreach ($f in $fichiers) {
    if ($f.Name -match '(^|/)\.\.(/|$)|[:\\]') { throw "chemin refusé dans le manifeste : $($f.Name)" }
}
# Seize à la fois : un par un, ces 300 fichiers prenaient près d'une minute. Un fichier qui rate quatre fois arrête tout.
$repris = $fichiers | ForEach-Object -ThrottleLimit 16 -Parallel {
    $ErrorActionPreference = 'Stop'
    $relatif = $_.Name
    $hash = $_.Value.h
    $destination = Join-Path $using:racine $relatif
    [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
    $tentative = 0
    while ($true) {
        try {
            $client = New-Object System.Net.WebClient
            $client.Headers['X-Admin'] = $using:cle
            $client.Headers['X-Salon'] = 'appli'
            $gz = $client.DownloadData("$using:url/objet/$hash")
            $flux = New-Object IO.Compression.GZipStream((New-Object IO.MemoryStream(, $gz)), [IO.Compression.CompressionMode]::Decompress)
            $sortie = New-Object IO.MemoryStream
            $flux.CopyTo($sortie)
            $flux.Dispose()
            $octets = $sortie.ToArray()
            $obtenu = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($octets)).ToLowerInvariant()
            if ($obtenu -ne $hash) { throw "fichier abîmé : $relatif" }
            [IO.File]::WriteAllBytes($destination, $octets)
            $relatif
            break
        }
        catch {
            $tentative++
            if ($tentative -ge 4) { throw }
            Start-Sleep -Seconds (2 * $tentative)
        }
    }
}
# Publier sans l'un d'eux l'effacerait chez les joueurs.
if (@($repris).Count -ne $fichiers.Count) { throw "$(@($repris).Count) fichiers repris sur $($fichiers.Count) : rien n'est publié" }
Write-Host "Fichiers repris de la version en ligne."

# Un numéro dans l'exe : le cloud qu'un pote a créé pour ses serveurs suit alors l'appli (Installation.cs, CloudEnRetard).
# Date de ce commit : publier deux fois le même donne le même exe.
$secondes = git -C $racine show -s --format=%ct HEAD
if ([string]$secondes -notmatch '^[0-9]+$') { throw "date du commit illisible : rien n'est publié" }
$version = [DateTimeOffset]::FromUnixTimeSeconds([long]$secondes).UtcDateTime.ToString('yyyyMMddHHmm')
& (Join-Path $ici 'compiler.ps1') -Publier -Version $version
exit $LASTEXITCODE

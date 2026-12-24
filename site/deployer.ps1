# Met en ligne le site de Cloudex, à l'adresse « site » de reglages.json : bucket R2 « cloudex-site » (Cloudex.zip, fait par
# app\src\paquet.ps1), Worker « cloudex-site » relié à « cloudex-serveurs » (liaison JEU), et l'adresse rattachée
# au Worker. Le code d'invitation est dans site\code-invitation.txt (jamais commité), tiré au sort s'il
# manque.
#   -SansZip : ne renvoie pas Cloudex.zip (page et code seulement).
# Jeton Cloudflare : variable d'environnement CLOUDFLARE_API_TOKEN, écrit nulle part ni passé sur la ligne de
# commande de curl.
param([switch]$SansZip)
$ErrorActionPreference = 'Stop'
if (-not $env:CLOUDFLARE_API_TOKEN) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$nom = 'cloudex-site'
$seau = 'cloudex-site'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..')).Path
. (Join-Path $racine 'app\src\reglages.ps1')
$reglages = LireReglages $racine
$compte = $reglages.compte
$zone = $reglages.zone
$domaine = $reglages.site
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"

# curl lit le jeton dans l'environnement (--variable, curl 8.3 au moins) : il ne passe ni
# sur la ligne de commande ni par l'entrée standard, où PowerShell 5.1 ajoute un BOM.
function Cf {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$arguments)
    curl.exe -s -A agent-local --variable '%CLOUDFLARE_API_TOKEN' --expand-header 'Authorization: Bearer {{CLOUDFLARE_API_TOKEN}}' @arguments
}
function Json($methode, $url, $objet) {
    $f = Join-Path $env:TEMP 'cloudex-site-corps.json'
    [IO.File]::WriteAllText($f, (ConvertTo-Json -InputObject $objet -Depth 6 -Compress))
    $r = Cf -X $methode $url -H 'Content-Type: application/json' --data-binary "@$f"
    Remove-Item $f
    return $r
}
function Verifier($reponse, $etape) {
    $r = $reponse | ConvertFrom-Json
    if (-not $r.success) { throw "$etape : $reponse" }
    Write-Host "$etape : ok"
    return $r
}

# Code d'invitation : même alphabet que les codes d'accès (ni 0/O ni 1/I/L).
$fichierCode = Join-Path $ici 'code-invitation.txt'
if (-not (Test-Path $fichierCode)) {
    $alphabet = '23456789ABCDEFGHJKMNPQRSTUVWXYZ'
    $octets = New-Object byte[] 12
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($octets)
    $c = -join ($octets | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
    [IO.File]::WriteAllText($fichierCode, $c.Substring(0, 4) + '-' + $c.Substring(4, 4) + '-' + $c.Substring(8, 4) + "`n")
    Write-Host "Nouveau code d'invitation écrit dans $fichierCode"
}
$code = (Get-Content $fichierCode -Raw).Trim()
if ($code.Length -lt 8) { throw "Code d'invitation trop court dans $fichierCode (8 caractères au moins)." }

# Bucket et zip.
$seaux = (Verifier (Cf "$api/r2/buckets") 'Liste des buckets').result.buckets | ForEach-Object { $_.name }
if ($seaux -notcontains $seau) { Verifier (Json POST "$api/r2/buckets" @{ name = $seau }) "Bucket $seau" | Out-Null }
if (-not $SansZip) {
    $zip = Join-Path $racine 'Cloudex.zip'
    if (-not (Test-Path $zip)) { throw "Cloudex.zip manque : lance d'abord app\src\paquet.ps1." }
    Verifier (Cf -X PUT "$api/r2/buckets/$seau/objects/Cloudex.zip" -H 'Content-Type: application/zip' --data-binary "@$zip") 'Cloudex.zip' | Out-Null
}

# L'adresse du Worker des serveurs, pour /api/cloud.
$sous = (Verifier (Cf "$api/workers/subdomain") 'Nom workers.dev').result.subdomain

# Script : worker.js et pack.js (modules), index.html, commun.html, liste.html, serveur.html, pilote.html, joueurs.html, gestion.html, mods.html, poste.html, consoles.html, utilitaire.html, utilitaire-palworld.json, utilitaire-palworld-carte.json et utilitaire-minecraft.json (modules texte), secret et liaisons dans les métadonnées.
$meta = [ordered]@{
    main_module        = 'worker.js'
    compatibility_date = '2026-06-01'
    bindings           = @(
        @{ type = 'r2_bucket'; name = 'SEAU'; bucket_name = $seau },
        @{ type = 'secret_text'; name = 'CODE_INVITATION'; text = $code },
        # Réglages de cette installation : pages servies avec ces noms à la place de {{SITE}} et {{DOMAINE}}.
        @{ type = 'plain_text'; name = 'SITE'; text = $reglages.site },
        @{ type = 'plain_text'; name = 'DOMAINE'; text = $reglages.domaine },
        @{ type = 'plain_text'; name = 'CLOUD'; text = "https://$($reglages.worker).$sous.workers.dev" },
        # Facultatif : serveur montré en exemple sur la landing (« Voir une vraie page »).
        @{ type = 'plain_text'; name = 'EXEMPLE'; text = [string]$reglages.exemple },
        @{ type = 'ratelimit'; name = 'LIMITE'; namespace_id = '1092'; simple = @{ limit = 10; period = 60 } },
        # Page de chaque serveur (/<id>) : routes publiques du Worker des serveurs, en lecture seule.
        @{ type = 'service'; name = 'JEU'; service = $reglages.worker; environment = 'production' },
        @{ type = 'ratelimit'; name = 'LIMITE_TABLEAU'; namespace_id = '1093'; simple = @{ limit = 120; period = 60 } },
        # Images relayées pas encore en cache (pals, objets, carte de Palpagos, blocs) : à part des données.
        @{ type = 'ratelimit'; name = 'LIMITE_IMAGES'; namespace_id = '1095'; simple = @{ limit = 1200; period = 60 } }
    )
    # CLE_SITE n'est écrite nulle part sur ce PC : sans cette ligne, l'envoi l'effacerait chez Cloudflare.
    # Secrets gardés : CLE_SITE
    keep_bindings      = @('secret_text')
}
$fichierMeta = Join-Path $env:TEMP 'cloudex-site-meta.json'
[IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6 -Compress))
try {
    Verifier (Cf -X PUT "$api/workers/scripts/$nom" `
        -F "metadata=@$fichierMeta;type=application/json" `
        -F "worker.js=@$ici\worker.js;type=application/javascript+module" `
        -F "pack.js=@$ici\pack.js;type=application/javascript+module" `
        -F "index.html=@$ici\index.html;type=text/plain" `
        -F "commun.html=@$ici\commun.html;type=text/plain" `
        -F "liste.html=@$ici\liste.html;type=text/plain" `
        -F "serveur.html=@$ici\serveur.html;type=text/plain" `
        -F "pilote.html=@$ici\pilote.html;type=text/plain" `
        -F "joueurs.html=@$ici\joueurs.html;type=text/plain" `
        -F "gestion.html=@$ici\gestion.html;type=text/plain" `
        -F "mods.html=@$ici\mods.html;type=text/plain" `
        -F "poste.html=@$ici\poste.html;type=text/plain" `
        -F "consoles.html=@$ici\consoles.html;type=text/plain" `
        -F "utilitaire.html=@$ici\utilitaire.html;type=text/plain" `
        -F "utilitaire-palworld.json=@$ici\utilitaire-palworld.json;type=text/plain" `
        -F "utilitaire-palworld-carte.json=@$ici\utilitaire-palworld-carte.json;type=text/plain" `
        -F "utilitaire-minecraft.json=@$ici\utilitaire-minecraft.json;type=text/plain" `
        -F "creation-pvp.jpg=@$ici\creation-pvp.jpg;type=application/octet-stream" `
        -F "creation-monde-normal.jpg=@$ici\creation-monde-normal.jpg;type=application/octet-stream" `
        -F "creation-monde-flat.jpg=@$ici\creation-monde-flat.jpg;type=application/octet-stream" `
        -F "creation-monde-amplified.jpg=@$ici\creation-monde-amplified.jpg;type=application/octet-stream" `
        -F "creation-monde-large_biomes.jpg=@$ici\creation-monde-large_biomes.jpg;type=application/octet-stream" `
        -F "apercu.jpg=@$ici\apercu.jpg;type=application/octet-stream") 'Script' | Out-Null
} finally { Remove-Item $fichierMeta }

# Pas d'adresse workers.dev : le site ne se voit qu'à son domaine.
Verifier (Json POST "$api/workers/scripts/$nom/subdomain" @{ enabled = $false; previews_enabled = $false }) 'Adresse workers.dev coupée' | Out-Null
Verifier (Json PUT "$api/workers/domains" @{ environment = 'production'; hostname = $domaine; service = $nom; zone_id = $zone }) "Domaine $domaine" | Out-Null

# Après l'envoi : ce que worker.js lit dans son environnement est bien là. Une liaison absente ne
# fait pas d'erreur (le Worker s'en passe en silence) : on le dit ici.
try {
    $liaisons = (Verifier (Cf "$api/workers/scripts/$nom/settings") 'Liaisons').result.bindings | ForEach-Object { $_.name }
    foreach ($attendue in @('SEAU', 'CODE_INVITATION', 'LIMITE', 'JEU', 'LIMITE_TABLEAU', 'LIMITE_IMAGES', 'CLE_SITE', 'SITE', 'DOMAINE', 'CLOUD')) {
        if ($liaisons -notcontains $attendue) { Write-Warning "Liaison $attendue absente du Worker $nom." }
    }
} catch { Write-Warning "Liaisons du Worker $nom non relues : $_" }
Write-Host "En ligne : https://$domaine"

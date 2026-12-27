# Déploie le Worker « cloudex-mcp » (mcp.js), qui lit le seau, le Coordinateur et les routes /public/ de cloudex-serveurs :
# celui-ci doit être en ligne avant.
# Jeton Cloudflare : variable d'environnement CLOUDFLARE_API_TOKEN, jamais dans un fichier de ce dossier.
# Compte : reglages.json à la racine du dépôt (app\src\reglages.ps1).
# Le secret POIVRE (clé des empreintes des phrases) est créé au premier envoi et JAMAIS changé : tous les
# comptes en dépendent.
$ErrorActionPreference = 'Stop'
$jeton = $env:CLOUDFLARE_API_TOKEN
if (-not $jeton) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$nom = 'cloudex-mcp'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..\..')).Path
. (Join-Path $ici '..\reglages.ps1')
$reglages = LireReglages $racine
$compte = $reglages.compte
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"
$entete = @{ Authorization = "Bearer $jeton" }

function EnvoyerJson($methode, $url, $objet) {
    $f = Join-Path $env:TEMP 'cloudex-mcp-corps.json'
    [IO.File]::WriteAllText($f, (ConvertTo-Json -InputObject $objet -Depth 6))
    $r = curl.exe -s -X $methode $url -H "Authorization: Bearer $jeton" -H 'Content-Type: application/json' --data "@$f"
    Remove-Item $f
    return $r
}

function Verifier($reponse, $etape) {
    $r = $reponse | ConvertFrom-Json
    if (-not $r.success) { throw "$etape : $reponse" }
    Write-Host "$etape : ok"
}

$existants = (Invoke-RestMethod -Headers $entete "$api/workers/scripts").result | ForEach-Object { $_.id }
if ($existants -notcontains $reglages.worker) { throw "$($reglages.worker) doit être en ligne avant cloudex-mcp (app\src\worker\deployer.ps1, ou « worker » dans reglages.json)." }
$meta = [ordered]@{
    main_module        = 'mcp.js'
    compatibility_date = '2026-06-01'
    # node:zlib (inflateSync) pour les chunks des régions.
    # global_fetch_strictly_public : appelé par cloudex-commun, il doit pouvoir le rappeler sur son domaine.
    compatibility_flags = @('nodejs_compat', 'global_fetch_strictly_public')
    bindings           = @(
        @{ type = 'r2_bucket'; name = 'SEAU'; bucket_name = $reglages.seau },
        # Le Coordinateur de chaque serveur (qui héberge, qui joue), tenu par cloudex-serveurs.
        @{ type = 'durable_object_namespace'; name = 'COORD'; class_name = 'Coordinateur'; script_name = $reglages.worker },
        # Routes /public/ de cloudex-serveurs (morts, joueurs Palworld, pals), sans passer par Internet.
        @{ type = 'service'; name = 'JEU'; service = $reglages.worker },
        # Comptes, agents reliés et jetons (empreintes seulement).
        @{ type = 'durable_object_namespace'; name = 'GARDIEN'; class_name = 'Gardien' },
        # Phrases, inscriptions et jetons par IP ; appels d'outils par agent.
        @{ type = 'ratelimit'; name = 'LIMITE'; namespace_id = '1097'; simple = @{ limit = 30; period = 60 } },
        @{ type = 'ratelimit'; name = 'LIMITE_OUTILS'; namespace_id = '1098'; simple = @{ limit = 120; period = 60 } }
    )
    # Secrets gardés : POIVRE
    keep_bindings      = @('secret_text')
    # Lire une région ou chercher dans 256 blocs de rayon demande plus que les 30 s de processeur par défaut.
    limits             = @{ cpu_ms = 120000 }
}
if ($reglages.offreGratuite) { $meta.bindings += @{ type = 'plain_text'; name = 'CALCUL_A_PART'; text = '1' } }
# Nom de ce cloud à l'adresse commune (commun.js) : seulement sur le compte Cloudflare qui la tient.
if ($reglages.nomCommun) { $meta.bindings += @{ type = 'plain_text'; name = 'COMMUN'; text = $reglages.nomCommun } }
if ($existants -notcontains $nom) { $meta.migrations = @{ new_tag = 'v1'; new_sqlite_classes = @('Gardien') } }

function Envoyer($meta) {
    $fichierMeta = Join-Path $env:TEMP 'cloudex-mcp-meta.json'
    [IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6))
    $r = curl.exe -s -X PUT "$api/workers/scripts/$nom" -H "Authorization: Bearer $jeton" `
        -F "metadata=@$fichierMeta;type=application/json" `
        -F "mcp.js=@$ici\mcp.js;type=application/javascript+module" `
        -F "mcp-outils.js=@$ici\mcp-outils.js;type=application/javascript+module" `
        -F "mcp-monde.js=@$ici\mcp-monde.js;type=application/javascript+module" `
        -F "mcp-mots.js=@$ici\mcp-mots.js;type=application/javascript+module" `
        -F "mcp-agents.js=@$ici\mcp-agents.js;type=application/javascript+module" `
        -F "mcp-images.js=@$ici\mcp-images.js;type=application/javascript+module" `
        -F "regions.js=@$ici\regions.js;type=application/javascript+module" `
        -F "troncons.wasm=@$ici\troncons.wasm;type=application/wasm"
    Remove-Item $fichierMeta
    return $r
}
$r = Envoyer $meta
if (-not ($r | ConvertFrom-Json).success -and $r -match 'cpu_ms|limits|plan') {
    # Offre gratuite de Workers : pas de réglage du processeur (10 ms par appel, 30 s avec offreGratuite dans reglages.json).
    Write-Warning 'Limite de processeur refusée (offre gratuite ?) : envoi sans elle.'
    $meta.Remove('limits')
    $r = Envoyer $meta
}
Verifier $r 'Script'
Verifier (EnvoyerJson POST "$api/workers/scripts/$nom/subdomain" @{ enabled = $true; previews_enabled = $false }) 'Adresse workers.dev'

$secrets = (Invoke-RestMethod -Headers $entete "$api/workers/scripts/$nom/secrets").result | ForEach-Object { $_.name }
if ($secrets -notcontains 'POIVRE') {
    $octets = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($octets)
    $poivre = -join ($octets | ForEach-Object { $_.ToString('x2') })
    Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/secrets" @{ name = 'POIVRE'; text = $poivre; type = 'secret_text' }) 'Secret POIVRE (créé)'
}

try {
    $liaisons = (Invoke-RestMethod -Headers $entete "$api/workers/scripts/$nom/settings").result.bindings | ForEach-Object { $_.name }
    foreach ($attendue in @('SEAU', 'COORD', 'JEU', 'GARDIEN', 'LIMITE', 'LIMITE_OUTILS', 'POIVRE')) {
        if ($liaisons -notcontains $attendue) { Write-Warning "Liaison $attendue absente du Worker $nom." }
    }
} catch { Write-Warning "Liaisons du Worker $nom non relues : $_" }
$sous = (Invoke-RestMethod -Headers $entete "$api/workers/subdomain").result.subdomain
Write-Host "Adresse du connecteur MCP : https://$nom.$sous.workers.dev/mcp"

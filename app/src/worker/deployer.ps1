# Déploie le Worker des serveurs (« cloudex-serveurs », ou « worker » de reglages.json) sur Cloudflare.
# Onze modules : cloudex-serveurs.js (principal), canal.js (site et PC des joueurs), regions.js (différence de deux régions), blocs.js (blocs changés), semaine.js (page : la semaine), recap.js (le mois raconté),
# palworld.js (lecture des mondes Palworld), ses tables palworld-donnees.js, ooz.wasm (décompresseur Oodle), carte.wasm (dessin de
# la carte) et troncons.wasm (zlib d'origine ; un Worker ne compile pas de WebAssembly à la volée).
# Le jeton Cloudflare se passe par la variable d'environnement CLOUDFLARE_API_TOKEN :
# il ne doit jamais être écrit dans un fichier de ce dossier.
#   -Secrets : renvoie aussi au Worker la clé d'admin (app\src\cle-admin.txt). Jamais l'ancienne clé
#              partagée (CLE) : une fois retirée chez Cloudflare, elle ne revient pas.
# Compte, domaine et site : reglages.json à la racine du dépôt (voir app\src\reglages.ps1).
#   -JetonDns : crée un jeton Cloudflare qui ne peut que modifier le DNS du domaine
#              et le donne au Worker (secret CF_DNS) : il y écrit l'adresse des serveurs
#              créés depuis l'appli. Le jeton ne passe par aucun fichier gardé.
param([switch]$Secrets, [switch]$JetonDns)
$ErrorActionPreference = 'Stop'
$jeton = $env:CLOUDFLARE_API_TOKEN
if (-not $jeton) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..\..')).Path
. (Join-Path $ici '..\reglages.ps1')
$reglages = LireReglages $racine
$compte = $reglages.compte
$nom = $reglages.worker
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"
$entete = @{ Authorization = "Bearer $jeton" }

function EnvoyerJson($methode, $url, $objet) {
    $f = Join-Path $env:TEMP 'cloudex-serveurs-corps.json'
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

# Première fois : il faut créer la classe du Durable Object (migration v1).
$existants = (Invoke-RestMethod -Headers $entete "$api/workers/scripts").result | ForEach-Object { $_.id }
# Installée sous l'ancien nom : sans ce refus, un deuxième Worker naîtrait à côté, sans les serveurs.
if ($existants -notcontains $nom -and $existants -contains 'survie-gifi') {
    throw 'Cette installation tourne sous le nom survie-gifi : ajoute "worker": "survie-gifi" dans reglages.json.'
}
$meta = [ordered]@{
    main_module        = 'cloudex-serveurs.js'
    compatibility_date = '2026-06-01'
    # node:zlib (inflateSync) pour décompresser vite les régions de la carte.
    compatibility_flags = @('nodejs_compat')
    bindings           = @(
        @{ type = 'r2_bucket'; name = 'SEAU'; bucket_name = $reglages.seau },
        @{ type = 'durable_object_namespace'; name = 'COORD'; class_name = 'Coordinateur' },
        # Réglages de cette installation (reglages.json) : domaine des adresses de jeu, sa zone, le site.
        @{ type = 'plain_text'; name = 'DOMAINE'; text = $reglages.domaine },
        @{ type = 'plain_text'; name = 'ZONE_DNS'; text = $reglages.zone },
        @{ type = 'plain_text'; name = 'SITE'; text = ('https://' + $reglages.site) },
        # Routes sans clé appelées en direct (/public/) : limite d'appels par IP. Sans cette
        # ligne, l'envoi retire la liaison et cloudex-serveurs.js ne limite plus rien, sans erreur.
        @{ type = 'ratelimit'; name = 'LIMITE_PUBLIC'; namespace_id = '1094'; simple = @{ limit = 120; period = 60 } }
    )
    # Les secrets ne sont pas renvoyés à chaque fois : Cloudflare garde ceux qui sont déjà là.
    # Secrets gardés : ADMIN, CLE, CF_DNS, CLE_SITE, SANS_TRONCONS
    keep_bindings      = @('secret_text')
}
# Compte Workers gratuit : les calculs (Palworld, carte, envois) passent à côté des 10 ms, comme dans une
# installation guidée (voir CALCUL_A_PART dans cloudex-serveurs.js).
if ($reglages.offreGratuite) { $meta.bindings += @{ type = 'plain_text'; name = 'CALCUL_A_PART'; text = '1' } }
if ($existants -notcontains $nom) { $meta.migrations = @{ new_tag = 'v1'; new_sqlite_classes = @('Coordinateur') } }
$fichierMeta = Join-Path $env:TEMP 'cloudex-serveurs-meta.json'
[IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6))

Verifier (curl.exe -s -X PUT "$api/workers/scripts/$nom" -H "Authorization: Bearer $jeton" `
    -F "metadata=@$fichierMeta;type=application/json" `
    -F "cloudex-serveurs.js=@$ici\cloudex-serveurs.js;type=application/javascript+module" `
    -F "canal.js=@$ici\canal.js;type=application/javascript+module" `
    -F "regions.js=@$ici\regions.js;type=application/javascript+module" `
    -F "blocs.js=@$ici\blocs.js;type=application/javascript+module" `
    -F "semaine.js=@$ici\semaine.js;type=application/javascript+module" `
    -F "recap.js=@$ici\recap.js;type=application/javascript+module" `
    -F "palworld.js=@$ici\palworld.js;type=application/javascript+module" `
    -F "palworld-donnees.js=@$ici\palworld-donnees.js;type=application/javascript+module" `
    -F "ooz.wasm=@$ici\ooz.wasm;type=application/wasm" `
    -F "carte.wasm=@$ici\carte.wasm;type=application/wasm" `
    -F "troncons.wasm=@$ici\troncons.wasm;type=application/wasm") 'Script'

Verifier (EnvoyerJson POST "$api/workers/scripts/$nom/subdomain" @{ enabled = $true; previews_enabled = $false }) 'Adresse workers.dev'
Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/schedules" @(@{ cron = '17 4 * * *' })) 'Ménage quotidien'

if ($Secrets) {
    $admin = (Get-Content (Join-Path $racine 'app\src\cle-admin.txt') -Raw).Trim()
    Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/secrets" @{ name = 'ADMIN'; text = $admin; type = 'secret_text' }) 'Secret ADMIN'
}

if ($JetonDns) {
    $zone = $reglages.zone
    $groupe = (Invoke-RestMethod -Headers $entete "$api/tokens/permission_groups?name=DNS%20Write").result | Select-Object -First 1
    if (-not $groupe) { throw 'Permission « DNS Write » introuvable chez Cloudflare.' }
    $corps = @{
        name     = ($nom + ' : DNS de ' + $reglages.domaine)
        policies = @(@{
            effect            = 'allow'
            resources         = @{ "com.cloudflare.api.account.zone.$zone" = '*' }
            permission_groups = @(@{ id = $groupe.id })
        })
    }
    $r = (EnvoyerJson POST "$api/tokens" $corps) | ConvertFrom-Json
    if (-not $r.success) { throw ('Jeton DNS : ' + ($r.errors | ConvertTo-Json -Compress)) }
    Write-Host ('Jeton DNS : ok (' + $r.result.id + ')')
    Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/secrets" @{ name = 'CF_DNS'; text = $r.result.value; type = 'secret_text' }) 'Secret CF_DNS'
}

# Après l'envoi : ce que cloudex-serveurs.js lit dans son environnement est bien là. Une liaison absente
# ne fait pas d'erreur (le Worker s'en passe en silence) : on le dit ici.
try {
    $liaisons = (Invoke-RestMethod -Headers $entete "$api/workers/scripts/$nom/settings").result.bindings | ForEach-Object { $_.name }
    foreach ($attendue in @('SEAU', 'COORD', 'LIMITE_PUBLIC', 'ADMIN', 'CLE_SITE', 'DOMAINE', 'ZONE_DNS', 'SITE')) {
        if ($liaisons -notcontains $attendue) { Write-Warning "Liaison $attendue absente du Worker $nom." }
    }
} catch { Write-Warning "Liaisons du Worker $nom non relues : $_" }

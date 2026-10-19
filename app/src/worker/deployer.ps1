# Déploie le Worker « survie-gifi » (coordination du serveur partagé) sur Cloudflare.
# Le jeton Cloudflare se passe par la variable d'environnement CLOUDFLARE_API_TOKEN :
# il ne doit jamais être écrit dans un fichier de ce dossier.
#   -Secrets : renvoie aussi au Worker la clé partagée (app\connexion.txt)
#              et la clé d'admin (app\src\cle-admin.txt).
param([switch]$Secrets)
$ErrorActionPreference = 'Stop'
$jeton = $env:CLOUDFLARE_API_TOKEN
if (-not $jeton) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$compte = '00000000000000000000000000000000'
$nom = 'survie-gifi'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..\..')).Path
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"
$entete = @{ Authorization = "Bearer $jeton" }

function EnvoyerJson($methode, $url, $objet) {
    $f = Join-Path $env:TEMP 'survie-gifi-corps.json'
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
$meta = [ordered]@{
    main_module        = 'survie-gifi.js'
    compatibility_date = '2026-06-01'
    bindings           = @(
        @{ type = 'r2_bucket'; name = 'SEAU'; bucket_name = 'survie-gifi' },
        @{ type = 'durable_object_namespace'; name = 'COORD'; class_name = 'Coordinateur' }
    )
    keep_bindings      = @('secret_text')
}
if ($existants -notcontains $nom) { $meta.migrations = @{ new_tag = 'v1'; new_sqlite_classes = @('Coordinateur') } }
$fichierMeta = Join-Path $env:TEMP 'survie-gifi-meta.json'
[IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6))

Verifier (curl.exe -s -X PUT "$api/workers/scripts/$nom" -H "Authorization: Bearer $jeton" `
    -F "metadata=@$fichierMeta;type=application/json" `
    -F "survie-gifi.js=@$ici\survie-gifi.js;type=application/javascript+module") 'Script'

Verifier (EnvoyerJson POST "$api/workers/scripts/$nom/subdomain" @{ enabled = $true; previews_enabled = $false }) 'Adresse workers.dev'
Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/schedules" @(@{ cron = '17 4 * * *' })) 'Ménage quotidien'

if ($Secrets) {
    $connexion = Get-Content (Join-Path $racine 'app\connexion.txt')
    $cle = ($connexion | Where-Object { $_ -like 'cle=*' }) -replace '^cle=', ''
    $admin = (Get-Content (Join-Path $racine 'app\src\cle-admin.txt') -Raw).Trim()
    foreach ($s in @(@{ name = 'CLE'; text = $cle }, @{ name = 'ADMIN'; text = $admin })) {
        Verifier (EnvoyerJson PUT "$api/workers/scripts/$nom/secrets" @{ name = $s.name; text = $s.text; type = 'secret_text' }) ("Secret " + $s.name)
    }
}

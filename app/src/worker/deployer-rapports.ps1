# Déploie le Worker « cloudex-rapports » (rapports.js) et sa base D1 : les rapports de plantage de toutes les applis, chez
# l'auteur de Cloudex seulement. Une installation n'en a pas besoin.
# Jeton Cloudflare : variable d'environnement CLOUDFLARE_API_TOKEN, jamais dans un fichier de ce dossier.
# Compte : reglages.json à la racine du dépôt (app\src\reglages.ps1).
$ErrorActionPreference = 'Stop'
$jeton = $env:CLOUDFLARE_API_TOKEN
if (-not $jeton) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$nom = 'cloudex-rapports'
$adresse = 'rapports.playcloudex.com'   # Plantage.Adresse, dans l'appli
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $ici '..\reglages.ps1')
$compte = (LireReglages (Resolve-Path (Join-Path $ici '..\..\..')).Path).compte
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"
$entete = @{ Authorization = "Bearer $jeton" }
function Json($methode, $chemin, $objet) {
    (Invoke-RestMethod -Method $methode -Headers $entete "$api/$chemin" -ContentType 'application/json' -Body (ConvertTo-Json $objet -Depth 6)).result
}

$base = (Invoke-RestMethod -Headers $entete "$api/d1/database?name=$nom").result | Where-Object { $_.name -eq $nom }
if (-not $base) { $base = Json POST 'd1/database' @{ name = $nom } }
$null = Json POST "d1/database/$($base.uuid)/query" @{ sql = 'CREATE TABLE IF NOT EXISTS rapports (id INTEGER PRIMARY KEY, recu INTEGER NOT NULL, quand INTEGER NOT NULL, quoi TEXT NOT NULL, version INTEGER NOT NULL, windows TEXT NOT NULL, jeu TEXT NOT NULL, journal TEXT NOT NULL); CREATE INDEX IF NOT EXISTS rapports_recu ON rapports (recu);' }

$meta = @{
    main_module        = 'rapports.js'
    compatibility_date = '2026-06-01'
    bindings           = @(
        @{ type = 'd1'; name = 'BASE'; id = $base.uuid },
        @{ type = 'ratelimit'; name = 'LIMITE'; namespace_id = '1099'; simple = @{ limit = 5; period = 60 } }
    )
    keep_bindings      = @('secret_text')
}
$fichierMeta = [IO.Path]::GetTempFileName()
[IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6))
$r = curl.exe -s -X PUT "$api/workers/scripts/$nom" -H "Authorization: Bearer $jeton" -F "metadata=@$fichierMeta;type=application/json" -F "rapports.js=@$ici\rapports.js;type=application/javascript+module"
Remove-Item $fichierMeta
if (-not ($r | ConvertFrom-Json).success) { throw "Script : $r" }
$null = Json PUT 'workers/domains' @{ hostname = $adresse; service = $nom; zone_name = 'playcloudex.com' }
Write-Host "En ligne : https://$adresse"

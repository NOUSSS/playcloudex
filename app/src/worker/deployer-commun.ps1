# Déploie le Worker « cloudex-commun » (commun.js) sur mcp.playcloudex.com : l'adresse MCP de tous les Cloudex, chez l'auteur de
# Cloudex seulement. Une installation n'en a pas besoin.
# Jeton Cloudflare : variable d'environnement CLOUDFLARE_API_TOKEN, jamais dans un fichier de ce dossier.
# Compte : reglages.json à la racine du dépôt (app\src\reglages.ps1). Le secret POIVRE est créé au premier envoi, jamais changé.
$ErrorActionPreference = 'Stop'
$jeton = $env:CLOUDFLARE_API_TOKEN
if (-not $jeton) { throw 'Définis CLOUDFLARE_API_TOKEN avant de lancer ce script.' }
$nom = 'cloudex-commun'
$adresse = 'mcp.playcloudex.com'   # ADRESSE_COMMUNE dans mcp.js, Compte.Commune dans l'appli
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $ici '..\reglages.ps1')
$compte = (LireReglages (Resolve-Path (Join-Path $ici '..\..\..')).Path).compte
$api = "https://api.cloudflare.com/client/v4/accounts/$compte"
$entete = @{ Authorization = "Bearer $jeton" }
function Json($methode, $chemin, $objet) {
    (Invoke-RestMethod -Method $methode -Headers $entete "$api/$chemin" -ContentType 'application/json' -Body (ConvertTo-Json $objet -Depth 6)).result
}

$existants = (Invoke-RestMethod -Headers $entete "$api/workers/scripts").result | ForEach-Object { $_.id }
$meta = @{
    main_module         = 'commun.js'
    compatibility_date  = '2026-06-01'
    # global_fetch_strictly_public : joindre aussi une installation guidée de ce même compte Cloudflare.
    compatibility_flags = @('nodejs_compat', 'global_fetch_strictly_public')
    bindings            = @(
        @{ type = 'durable_object_namespace'; name = 'GARDIEN'; class_name = 'Commun' },
        @{ type = 'service'; name = 'MAISON'; service = 'cloudex-mcp' },
        @{ type = 'ratelimit'; name = 'LIMITE'; namespace_id = '1100'; simple = @{ limit = 30; period = 60 } },
        @{ type = 'ratelimit'; name = 'LIMITE_OUTILS'; namespace_id = '1101'; simple = @{ limit = 120; period = 60 } }
    )
    # Secrets gardés : POIVRE
    keep_bindings       = @('secret_text')
}
if ($existants -notcontains $nom) { $meta.migrations = @{ new_tag = 'v1'; new_sqlite_classes = @('Commun') } }
$fichierMeta = [IO.Path]::GetTempFileName()
[IO.File]::WriteAllText($fichierMeta, ($meta | ConvertTo-Json -Depth 6))
$envoi = @('-F', "metadata=@$fichierMeta;type=application/json")
foreach ($m in 'commun', 'mcp', 'mcp-outils', 'mcp-monde', 'mcp-mots', 'mcp-agents', 'mcp-images') { $envoi += '-F', "$m.js=@$ici\$m.js;type=application/javascript+module" }
$r = curl.exe -s -X PUT "$api/workers/scripts/$nom" -H "Authorization: Bearer $jeton" @envoi
Remove-Item $fichierMeta
if (-not ($r | ConvertFrom-Json).success) { throw "Script : $r" }

if (((Invoke-RestMethod -Headers $entete "$api/workers/scripts/$nom/secrets").result | ForEach-Object { $_.name }) -notcontains 'POIVRE') {
    $octets = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($octets)
    $null = Json PUT "workers/scripts/$nom/secrets" @{ name = 'POIVRE'; text = -join ($octets | ForEach-Object { $_.ToString('x2') }); type = 'secret_text' }
}
$null = Json PUT 'workers/domains' @{ hostname = $adresse; service = $nom; zone_name = 'playcloudex.com' }
Write-Host "En ligne : https://$adresse/mcp"

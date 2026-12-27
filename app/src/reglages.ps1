# Réglages de cette installation de Cloudex : lus dans reglages.json, à la racine du dépôt (hors git,
# modèle : reglages.exemple.json). Chargé par les scripts de mise en ligne : . (Join-Path ... 'reglages.ps1').
# offreGratuite (facultatif) : true pour un compte sans l'offre payante des Workers.
# nomCommun (facultatif) : « playcloudex.com » sur le compte Cloudflare qui tient mcp.playcloudex.com, jamais ailleurs.
# worker (facultatif) : nom du Worker des serveurs, « cloudex-serveurs » par défaut ; seau : celui du seau R2 des
# mondes, le même par défaut. Un seau ne se renomme pas : une ancienne installation met « survie-gifi » en worker.
# Rend un objet : compte (identifiant du compte Cloudflare), zone (identifiant de la zone du domaine),
# domaine (exemple.fr : les adresses de jeu sont <serveur>.exemple.fr) et site (cloudex.exemple.fr).
function LireReglages([string]$racine) {
    $f = Join-Path $racine 'reglages.json'
    if (-not (Test-Path $f)) {
        throw "reglages.json manque à la racine du dépôt : copie reglages.exemple.json en reglages.json et remplis-le (docs/installation-manuelle.md, étape 2)."
    }
    $r = Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($champ in @('compte', 'zone', 'domaine', 'site')) {
        $v = [string]$r.$champ
        if (-not $v -or $v -like '<*') { throw "reglages.json : « $champ » n'est pas rempli." }
    }
    if ($r.compte -notmatch '^[0-9a-f]{32}$') { throw "reglages.json : « compte » doit faire 32 caractères (0-9, a-f)." }
    if ($r.zone -notmatch '^[0-9a-f]{32}$') { throw "reglages.json : « zone » doit faire 32 caractères (0-9, a-f)." }
    $r.domaine = ([string]$r.domaine).ToLower().Trim('.')
    $r.site = ([string]$r.site).ToLower() -replace '^https?://', '' -replace '/+$', ''
    if (-not $r.site.EndsWith('.' + $r.domaine) -and $r.site -ne $r.domaine) { throw "reglages.json : « site » doit être dans « domaine » ($($r.domaine))." }
    if (-not $r.worker) { $r | Add-Member -NotePropertyName worker -NotePropertyValue 'cloudex-serveurs' -Force }
    if (-not $r.seau) { $r | Add-Member -NotePropertyName seau -NotePropertyValue $r.worker -Force }
    return $r
}

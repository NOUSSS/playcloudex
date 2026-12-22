# Gère les serveurs enregistrés dans le cloud : nom, code d'accès, adresses.
# Le code d'accès est ce qu'on donne aux joueurs d'un serveur ; le Worker le tire au hasard.
#   serveurs.ps1                            liste les serveurs et leurs codes
#   serveurs.ps1 -Id lagon2 -Nom "Survie 2"  crée le serveur (ou le renomme), avec en option :
#       -Java minecraft2.<domaine> -Bedrock bedrock2.<domaine> -PortBedrock 12345
#       -SousDomaine survie2 : lui donne l'adresse survie2.<domaine> et ses deux ports (sinon il ne se
#       joint que depuis le PC qui héberge) ; le Worker la dirige vers la box de celui qui héberge
#   serveurs.ps1 -Id foret -Nom "La forêt" -Jeu sotf   une partie de Sons of the Forest (pas
#       de serveur ni d'adresse : l'hôte la lance dans le jeu, voir Sotf.cs) ; -Jeu minecraft
#       par défaut. Le jeu se choisit à la création : celui d'un serveur existant ne change pas
#   serveurs.ps1 -Id lagon2 -NouveauCode     change le code (l'ancien ne marche plus du tout)
#   serveurs.ps1 -Id test -Reparer          le monde courant manque dans le cloud (effacé à la
#       main) : revient à la dernière version qui existe encore, ou à un cloud vide (le
#       prochain hébergeur y envoie alors son dossier). N'efface rien ; personne ne doit héberger.
#   serveurs.ps1 -Id survie2 -Dns           refait les entrées DNS de <id>.<domaine> (l'appli le fait à
#       chaque hébergement).
#   serveurs.ps1 -Id foret -Supprimer       supprime le serveur pour tout le monde (bouton
#       « Supprimer le serveur » de l'appli) : son code ne marche plus et l'appli de chacun le
#       retire de sa liste. Rien n'est effacé (mondes gardés dans le cloud, son adresse se
#       libère) ; personne ne doit l'héberger. Survie Lagon (principal) ne se supprime pas.
#   serveurs.ps1 -Id foret -Restaurer       remet un serveur supprimé, avec son code et ses mondes.
# Ce qui n'est pas donné ne change pas. -Url et -Admin : un autre Worker (tests) ; par
# défaut, l'adresse de app\connexion.txt et la clé d'admin de app\src\cle-admin.txt.
param([string]$Id, [string]$Nom, [string]$Java, [string]$Bedrock, [string]$PortBedrock,
      [string]$SousDomaine,
      [switch]$NouveauCode, [switch]$Reparer, [switch]$Dns, [switch]$Supprimer, [switch]$Restaurer,
      [ValidateSet('minecraft', 'sotf')][string]$Jeu, [string]$Url, [string]$Admin)
$ErrorActionPreference = 'Stop'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
if (-not $Url) {
    $ligne = Get-Content (Join-Path $racine 'app\connexion.txt') | Where-Object { $_ -like 'url=*' } | Select-Object -First 1
    $Url = $ligne.Substring(4).Trim().TrimEnd('/')
}
if (-not $Admin) { $Admin = (Get-Content (Join-Path $ici 'cle-admin.txt') -Raw).Trim() }
$entetes = @{ 'X-Admin' = $Admin }

function Afficher($id, $s) {
    $a = $s.adresses
    Write-Host ''
    $typeJeu = if ($s.jeu -eq 'sotf') { ', Sons of the Forest' } else { '' }
    Write-Host ("{0}  ({1}{2})" -f $s.nom, $id, $typeJeu)
    Write-Host ("  Code d'accès : {0}" -f $s.code)
    if ($s.dns) { Write-Host ("  Adresse DNS  : {0} (tenue à jour par le Worker)" -f $s.dns) }
    if ($a -and $a.java) { Write-Host ("  Java         : {0}" -f $a.java) }
    if ($a -and $a.bedrock) { Write-Host ("  Bedrock      : {0} port {1}" -f $a.bedrock, $a.portBedrock) }
    if ($s.relais) { Write-Host ("  Emplacement  : {0}" -f $s.relais) }
    elseif ($s.jeu -ne 'sotf') { Write-Host '  Emplacement  : aucun (joignable seulement depuis le PC qui héberge)' }
}

$registre = Invoke-RestMethod -Uri "$Url/admin/serveurs" -Headers $entetes
if (-not $Id) {
    $liste = @($registre.serveurs.PSObject.Properties)
    if ($liste.Count -eq 0) { Write-Host 'Aucun serveur enregistré.' }
    foreach ($p in $liste) { Afficher $p.Name $p.Value }
    $supprimes = @(if ($registre.supprimes) { $registre.supprimes.PSObject.Properties })
    if ($supprimes.Count) {
        Write-Host ''
        Write-Host ("Supprimés (-Restaurer les remet) : {0}" -f (($supprimes | ForEach-Object { "{0} ({1})" -f $_.Value.nom, $_.Name }) -join ', '))
    }
    return
}

if ($Supprimer -or $Restaurer) {
    $route = if ($Supprimer) { 'supprimer' } else { 'restaurer' }
    $json = ConvertTo-Json -InputObject @{ id = $Id }
    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/$route" -Headers $entetes `
            -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    } catch {
        $detail = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
        if ($detail -match '"heberge"') { throw "Quelqu'un héberge $Id : réessaie quand il est arrêté." }
        if ($detail -match '"principal"') { throw "Survie Lagon (principal) ne se supprime pas." }
        if ($detail -match '"absent"') { throw "Aucun serveur $(if ($Supprimer) { '' } else { 'supprimé ' })d'identifiant $Id." }
        throw "Refusé : $detail"
    }
    if ($Supprimer) { Write-Host ("{0} : supprimé. Son code ne marche plus, les applis le retirent de leur liste ; ses mondes restent dans le cloud (-Restaurer le remet)." -f $Id) }
    else { Afficher $r.id $r }
    return
}

if ($Reparer) {
    $json = ConvertTo-Json -InputObject @{ id = $Id }
    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/reparer" -Headers $entetes `
            -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    } catch {
        $detail = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
        if ($detail -match '"occupe"') { throw "Quelqu'un héberge $Id : réessaie quand il est arrêté." }
        throw "Réparation refusée : $detail"
    }
    if ($r.inchange -and $r.generation -eq 0) { Write-Host ("{0} : rien à réparer (pas encore de monde dans le cloud)." -f $Id) }
    elseif ($r.inchange) { Write-Host ("{0} : rien à réparer (génération {1} présente dans le cloud)." -f $Id, $r.generation) }
    elseif ($r.generation -eq 0) { Write-Host ("{0} : génération {1} introuvable, plus aucune version dans le cloud. Le prochain hébergeur y enverra son dossier." -f $Id, $r.avant) }
    else { Write-Host ("{0} : génération {1} introuvable, retour à la génération {2}." -f $Id, $r.avant, $r.generation) }
    return
}

if ($Dns) {
    $json = ConvertTo-Json -InputObject @{ id = $Id }
    $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/dns" -Headers $entetes `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    if ($r.ok) { Write-Host ("{0} : DNS à jour ({1} entrée(s) écrite(s)), Java {2}, Bedrock {3} port {4}." -f $Id, $r.ecrites, $r.adresses.java, $r.adresses.bedrock, $r.adresses.portBedrock) }
    else { throw ("DNS de {0} pas mis à jour : {1} {2} {3}" -f $Id, $r.erreur, $r.nom, $r.detail) }
    return
}

# Adresses : on part de celles déjà enregistrées et on remplace ce qui est donné.
$avant = $registre.serveurs.$Id
$adresses = [ordered]@{}
if ($avant -and $avant.adresses) { foreach ($p in $avant.adresses.PSObject.Properties) { $adresses[$p.Name] = $p.Value } }
foreach ($champ in @(@('java', $Java), @('bedrock', $Bedrock), @('portBedrock', $PortBedrock))) {
    if ($champ[1]) { $adresses[$champ[0]] = $champ[1] }
}

$corps = [ordered]@{ id = $Id; adresses = $adresses }
if ($Nom) { $corps.nom = $Nom }
if ($Jeu) {
    # Le Worker refuse aussi (jeu-change) : adresses et dossier ne serviraient pas à l'autre jeu.
    $jeuAvant = if ($avant -and $avant.jeu) { $avant.jeu } else { 'minecraft' }
    if ($avant -and $jeuAvant -ne $Jeu) { throw "$Id est déjà un serveur $jeuAvant : son jeu ne change pas, crée un autre serveur" }
    $corps.jeu = $Jeu
}
if ($NouveauCode) { $corps.nouveauCode = $true }
if ($SousDomaine) {
    $corps.dns = $SousDomaine
    if (-not ($avant -and $avant.relais)) { $corps.relais = 'libre' }   # ses deux ports : le premier emplacement libre
}

$json = ConvertTo-Json -InputObject $corps -Depth 5
$r = Invoke-RestMethod -Method Post -Uri "$Url/admin/serveur" -Headers $entetes `
    -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
Afficher $r.id $r

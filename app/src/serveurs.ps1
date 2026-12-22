# Gère les serveurs enregistrés dans le cloud : nom, code d'accès, adresses, clé du tunnel playit.
# Le code d'accès est ce qu'on donne aux joueurs d'un serveur ; le Worker le tire au hasard.
#   serveurs.ps1                            liste les serveurs et leurs codes
#   serveurs.ps1 -Id lagon2 -Nom "Survie 2"  crée le serveur (ou le renomme), avec en option :
#       -Java minecraft2.<domaine> -Bedrock bedrock2.<domaine> -PortBedrock 12345
#       -PlayitJava xxx.tun.ply.gg:1234 -PlayitBedrock yyy.tun.ply.gg   (là où pointe le DNS)
#       -Playit chemin\playit.toml (clé de l'agent playit du serveur) ou -SansPlayit (l'ancienne
#       clé va dans adressesPerimees du registre ; pour libérer une adresse, -RetirerAdresse)
#   serveurs.ps1 -Id foret -Nom "La forêt" -Jeu sotf   une partie de Sons of the Forest (pas
#       de serveur ni de tunnel : l'hôte la lance dans le jeu, voir Sotf.cs) ; -Jeu minecraft
#       par défaut. Le jeu se choisit à la création : celui d'un serveur existant ne change pas
#   serveurs.ps1 -Id lagon2 -NouveauCode     change le code (l'ancien ne marche plus du tout)
#   serveurs.ps1 -Id test -Reparer          le monde courant manque dans le cloud (effacé à la
#       main) : revient à la dernière version qui existe encore, ou à un cloud vide (le
#       prochain hébergeur y envoie alors son dossier). N'efface rien ; personne ne doit héberger.
#   serveurs.ps1 -Id survie2 -Dns           serveur créé depuis l'appli : remet son adresse
#       <id>.<domaine> d'accord avec ses tunnels playit (l'appli le fait à chaque hébergement).
#   serveurs.ps1 -MaxAdresses 8             nombre d'adresses (agents) que permet le compte playit :
#       2 en gratuit (par défaut), plus avec Premium. Au-delà, l'appli propose de reprendre
#       l'adresse d'un autre serveur (création, « Lui donner une adresse »).
#   serveurs.ps1 -Id survie2 -RetirerAdresse  retire l'adresse du serveur (bouton « Retirer
#       l'adresse » de l'appli) : son agent playit garde ses tunnels et attend dans le cloud que
#       le prochain serveur qui a besoin d'une adresse le reprenne. Le serveur garde son monde,
#       son code et son sous-domaine ; personne ne doit l'héberger.
#   serveurs.ps1 -Id foret -Supprimer       supprime le serveur pour tout le monde (bouton
#       « Supprimer le serveur » de l'appli) : son code ne marche plus et l'appli de chacun le
#       retire de sa liste. Rien n'est effacé (mondes gardés dans le cloud, adresse playit mise de
#       côté) ; personne ne doit l'héberger. Survie Lagon (principal) ne se supprime pas.
#   serveurs.ps1 -Id foret -Restaurer       remet un serveur supprimé, avec son code et ses mondes.
#   serveurs.ps1 -ConfigRelais relais.json  donne au Worker le relais (VPS + rathole) et ses
#       emplacements : { hote, dns, port, cle, emplacements: { e1: { jeton, java, bedrock }… } }
#   serveurs.ps1 -Id survie2 -Relais e1     le serveur passe par l'emplacement e1 du relais au lieu
#       de playit (-SansRelais : plus de relais) ; -SousDomaine survie2 lui donne
#       survie2.<domaine>, que l'appli tient à jour à chaque hébergement (comme -Dns).
#   serveurs.ps1 -CouperRelais              plus de VPS : chaque hôte reçoit les joueurs chez lui.
#       Refait le DNS de tous les serveurs ; personne ne doit héberger, et tous les PC doivent avoir
#       une appli qui essaie la box (Direct.cs). -RemettreRelais revient au relais, gardé dans le registre.
#       Avec -Id test : ce serveur seulement (il lui faut un emplacement), les autres gardent le relais.
#   serveurs.ps1 -Id pvp -PublierFichiers plugins\PVP.jar,spigot.yml
#       version publiée d'un serveur Minecraft : ces fichiers (ou dossiers), pris dans -Dossier (par
#       défaut serveurs\<id>), sont posés chez l'hôte avant chaque lancement, même si quelqu'un héberge
#       en ce moment. Donner chaque fois la liste entière : elle remplace la précédente. Un jar de
#       plugins\ qui n'y est plus est retiré chez l'hôte, s'il n'a pas changé depuis. server.jar et les plugins que l'appli met à jour
#       demandent aussi plugins\NE-PAS-METTRE-A-JOUR.txt. Ce que le jeu écrit est refusé (monde, fiches
#       des joueurs, server.properties), et un réglage changé en jeu dans un fichier publié est perdu.
#   serveurs.ps1 -Id pvp -Publiee           montre la version publiée ;
#   serveurs.ps1 -Id pvp -SansPublication   n'en laisse plus : chacun garde les fichiers qu'il a.
# Ce qui n'est pas donné ne change pas. -Url et -Admin : un autre Worker (tests) ; par
# défaut, l'adresse de app\connexion.txt et la clé d'admin de app\src\cle-admin.txt.
param([string]$Id, [string]$Nom, [string]$Java, [string]$Bedrock, [string]$PortBedrock,
      [string]$PlayitJava, [string]$PlayitBedrock, [string]$Playit, [switch]$SansPlayit,
      [switch]$NouveauCode, [switch]$Reparer, [switch]$Dns, [switch]$RetirerAdresse, [switch]$Supprimer, [switch]$Restaurer,
      [int]$MaxAdresses, [ValidateSet('minecraft', 'sotf')][string]$Jeu, [string]$Url, [string]$Admin,
      [string]$Relais, [switch]$SansRelais, [string]$SousDomaine, [string]$ConfigRelais,
      [switch]$CouperRelais, [switch]$RemettreRelais,
      [string[]]$PublierFichiers, [string]$Dossier, [switch]$Publiee, [switch]$SansPublication)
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
    $tunnel = if ($s.playit) { 'oui' } else { 'non' }
    Write-Host ''
    $typeJeu = if ($s.jeu -eq 'sotf') { ', Sons of the Forest' } else { '' }
    Write-Host ("{0}  ({1}{2})" -f $s.nom, $id, $typeJeu)
    Write-Host ("  Code d'accès : {0}" -f $s.code)
    if ($s.dns) { Write-Host ("  Adresse DNS  : {0} (tenue à jour par le Worker)" -f $s.dns) }
    if ($a -and $a.java) { Write-Host ("  Java         : {0}" -f $a.java) }
    if ($a -and $a.bedrock) { Write-Host ("  Bedrock      : {0} port {1}" -f $a.bedrock, $a.portBedrock) }
    if (-not $s.playit -and $s.dns) {
        $retiree = @($registre.adressesLibres | Where-Object { $_ -and $_.de -eq $id }).Count -gt 0
        $tunnel = if ($retiree) { 'non (adresse retirée, elle attend dans le cloud ; sous-domaine gardé)' }
                  else { 'non (adresse passée à un autre serveur ou retirée, sous-domaine gardé)' }
    }
    if ($s.relais) { Write-Host ("  Relais       : emplacement {0}" -f $s.relais) }
    elseif ($s.jeu -ne 'sotf') { Write-Host ("  Tunnel playit: {0}" -f $tunnel) }
}

$registre = Invoke-RestMethod -Uri "$Url/admin/serveurs" -Headers $entetes
if ($ConfigRelais) {
    $config = Get-Content $ConfigRelais -Raw -Encoding UTF8 | ConvertFrom-Json
    $json = ConvertTo-Json -InputObject @{ relais = $config } -Depth 6
    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/reglages" -Headers $entetes `
            -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    } catch {
        $detail = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
        if ($detail -match '"relais-pris"') { throw "Un serveur utilise un emplacement absent du nouveau réglage : $detail" }
        throw "Réglage du relais refusé : $detail"
    }
    Write-Host ("Relais : {0} emplacement(s)." -f $r.relais)
    return
}
if ($CouperRelais -or $RemettreRelais) {
    if ($Id -and -not ($registre.serveurs.$Id -and $registre.serveurs.$Id.relais)) { throw "$Id n'a pas d'emplacement : lui en donner un d'abord (-SousDomaine et -Relais)." }
    $corps = if ($Id) { @{ id = $Id; sansVps = [bool]$CouperRelais } } else { @{ sansVps = [bool]$CouperRelais } }
    $route = if ($Id) { 'serveur' } else { 'reglages' }
    $json = ConvertTo-Json -InputObject $corps
    $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/$route" -Headers $entetes `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    if ($Id) { $coupe = [bool](Invoke-RestMethod -Uri "$Url/admin/serveurs" -Headers $entetes).serveurs.$Id.sansVps } else { $coupe = [bool]$r.sansVps }
    if ($coupe -ne [bool]$CouperRelais) { throw 'Le Worker en ligne ne connaît pas ce réglage : le redéployer d''abord.' }
    foreach ($p in @($registre.serveurs.PSObject.Properties | Where-Object { $_.Value.relais -and (-not $Id -or $_.Name -eq $Id) })) {
        $json = ConvertTo-Json -InputObject @{ id = $p.Name }
        try {
            $d = Invoke-RestMethod -Method Post -Uri "$Url/admin/dns" -Headers $entetes `
                -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
            if ($d.ok -eq $false) { throw ("{0} {1}" -f $d.erreur, $d.detail) }
            Write-Host ("{0} : adresse refaite." -f $p.Name)
        } catch { Write-Warning ("{0} : adresse pas refaite ({1}). À relancer : serveurs.ps1 -Id {0} -Dns" -f $p.Name, $_) }
    }
    Write-Host $(if ($coupe) { 'Relais coupé : chaque hôte reçoit les joueurs chez lui.' } else { 'Relais remis.' })
    return
}
if ($MaxAdresses) {
    $json = ConvertTo-Json -InputObject @{ playitMax = $MaxAdresses }
    $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/reglages" -Headers $entetes `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    Write-Host ("Adresses playit : {0} au plus." -f $r.playitMax)
    return
}
if (-not $Id) {
    $liste = @($registre.serveurs.PSObject.Properties)
    if ($liste.Count -eq 0) { Write-Host 'Aucun serveur enregistré.' }
    $avecAdresse = @($liste | Where-Object { $_.Value.playit }).Count
    $libres = @($registre.adressesLibres | Where-Object { $_ })
    $max = if ($registre.playitMax) { $registre.playitMax } else { 2 }
    # Une adresse retirée reste un agent du compte playit : elle compte dans le maximum.
    $texte = "Adresses playit : {0} sur {1}" -f ($avecAdresse + $libres.Count), $max
    if ($libres.Count) { $texte += " (dont {0} retirée(s), en attente : {1})" -f $libres.Count, (($libres | ForEach-Object { "celle de " + $_.nom }) -join ', ') }
    Write-Host $texte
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

if ($RetirerAdresse) {
    $json = ConvertTo-Json -InputObject @{ id = $Id }
    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Url/admin/liberer" -Headers $entetes `
            -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
    } catch {
        $detail = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
        if ($detail -match '"heberge"') { throw "Quelqu'un héberge $Id : réessaie quand il est arrêté." }
        if ($detail -match '"dns-manuel"') { throw "L'adresse de $Id est réglée à la main : elle ne peut pas être retirée." }
        if ($detail -match '"sans-adresse"') { throw "$Id n'a déjà plus d'adresse." }
        throw "Retrait refusé : $detail"
    }
    Write-Host ("{0} : adresse retirée. Elle attend dans le cloud ({1} en attente) : le prochain serveur créé la reprend, ou « Lui donner une adresse »." -f $Id, $r.libres)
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

if ($PublierFichiers -or $Publiee -or $SansPublication) {
    if (-not $registre.serveurs.$Id) { throw "Aucun serveur d'identifiant $Id." }
    $entetes['X-Salon'] = $Id
    if ($Publiee) {
        $v = Invoke-RestMethod -Uri "$Url/publiee" -Headers $entetes
        $noms = @($v.fichiers.PSObject.Properties | ForEach-Object { $_.Name })
        if (-not $noms.Count) { Write-Host ("{0} : pas de version publiée." -f $Id); return }
        Write-Host ("{0} : version publiée {1}, {2} fichier(s)." -f $Id, $v.version, $noms.Count)
        $noms | Sort-Object | ForEach-Object { Write-Host "  $_" }
        return
    }
    $corps = @{ fin = $true }
    if (-not $SansPublication) {
        if (-not $Dossier) { $Dossier = Join-Path (Join-Path $racine 'serveurs') $Id }
        $base = (Resolve-Path -LiteralPath $Dossier).Path.TrimEnd('\', '/')
        $fichiers = [ordered]@{}; $chemins = @{}
        foreach ($p in $PublierFichiers) {
            # -File lancé depuis un autre programme : la liste arrive en un seul texte, virgules comprises.
            foreach ($rel in ($p -split ',')) {
                $chemin = Join-Path $base $rel.Trim()
                # -Recurse sur un fichier chercherait son nom dans tous les sous-dossiers (PowerShell 5.1).
                $trouves = @(if (Test-Path -LiteralPath $chemin -PathType Container) { Get-ChildItem -LiteralPath $chemin -File -Recurse -Force } else { Get-Item -LiteralPath $chemin -Force })
                if (-not $trouves.Count) { throw "Dossier vide : $rel" }
                foreach ($f in $trouves) {
                    if (-not $f.FullName.StartsWith($base + [IO.Path]::DirectorySeparatorChar)) { throw "$rel n'est pas dans $base" }
                    $nom = $f.FullName.Substring($base.Length + 1).Replace('\', '/')
                    $h = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                    $fichiers[$nom] = @{ h = $h; t = $f.Length }
                    $chemins[$h] = $f.FullName
                }
            }
        }
        # Sans la marque, l'appli remettrait ces fichiers à leur dernière version juste après.
        $tenus = @($fichiers.Keys | Where-Object { $_ -match '^(server|plugins/(Geyser-Spigot|floodgate-spigot|ViaVersion|ViaBackwards|Chunky))\.jar$' })
        if ($tenus.Count -and -not $fichiers.Contains('plugins/NE-PAS-METTRE-A-JOUR.txt')) {
            throw ("L'appli met à jour toute seule {0} : publie aussi plugins\NE-PAS-METTRE-A-JOUR.txt (même vide), ou retire-les de la liste." -f ($tenus -join ', '))
        }
        $corps = @{ fichiers = $fichiers }
    }
    # Le Worker répond d'abord ce qui lui manque : seuls ces fichiers-là partent.
    $json = ConvertTo-Json -InputObject $corps -Depth 5
    for ($essai = 1; ; $essai++) {
        try {
            $r = Invoke-RestMethod -Method Post -Uri "$Url/publiee" -Headers $entetes `
                -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
            break
        } catch {
            $detail = if ($_.ErrorDetails) { $_.ErrorDetails.Message } else { $_.Exception.Message }
            $d = try { $detail | ConvertFrom-Json } catch { $null }
            if ($d -and $d.erreur -eq 'donnees') { throw ("Le jeu écrit lui-même ces fichiers, les publier ferait revenir en arrière à chaque lancement : {0}" -f ($d.refuses -join ', ')) }
            if ($essai -gt 1 -or -not ($d -and $d.manquants)) { throw "Publication refusée : $detail" }
        }
        $tmp = [IO.Path]::GetTempFileName()
        try {
            foreach ($h in $d.manquants) {
                $source = [IO.File]::OpenRead($chemins[$h]); $sortie = [IO.File]::Create($tmp)
                try {
                    $gz = New-Object IO.Compression.GZipStream($sortie, [IO.Compression.CompressionMode]::Compress)
                    $source.CopyTo($gz); $gz.Dispose()
                } finally { $source.Dispose(); $sortie.Dispose() }
                $envoi = $entetes + @{ 'X-Sha256-Gz' = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash.ToLowerInvariant() }
                $null = Invoke-RestMethod -Method Put -Uri "$Url/objet/$h" -Headers $envoi -ContentType 'application/gzip' -InFile $tmp -TimeoutSec 600
            }
        } finally { Remove-Item -LiteralPath $tmp }
    }
    if ($SansPublication) { Write-Host ("{0} : plus de version publiée. Chacun garde les fichiers qu'il a." -f $Id); return }
    Write-Host ("{0} : version {1} publiée, {2} fichier(s), posés au prochain lancement." -f $Id, $r.version, $fichiers.Count)
    if (@($r.retires).Count) { Write-Host ("  Retirés chez l'hôte : {0}" -f (@($r.retires | ForEach-Object { $_.chemin }) -join ', ')) }
    return
}

# Adresses : on part de celles déjà enregistrées et on remplace ce qui est donné.
$avant = $registre.serveurs.$Id
$adresses = [ordered]@{}
if ($avant -and $avant.adresses) { foreach ($p in $avant.adresses.PSObject.Properties) { $adresses[$p.Name] = $p.Value } }
foreach ($champ in @(@('java', $Java), @('bedrock', $Bedrock), @('portBedrock', $PortBedrock),
                     @('playitJava', $PlayitJava), @('playitBedrock', $PlayitBedrock))) {
    if ($champ[1]) { $adresses[$champ[0]] = $champ[1] }
}

$corps = [ordered]@{ id = $Id; adresses = $adresses }
if ($Nom) { $corps.nom = $Nom }
if ($Jeu) {
    # Le Worker refuse aussi (jeu-change) : clé playit, adresses et dossier ne serviraient pas à l'autre jeu.
    $jeuAvant = if ($avant -and $avant.jeu) { $avant.jeu } else { 'minecraft' }
    if ($avant -and $jeuAvant -ne $Jeu) { throw "$Id est déjà un serveur $jeuAvant : son jeu ne change pas, crée un autre serveur" }
    $corps.jeu = $Jeu
}
if ($NouveauCode) { $corps.nouveauCode = $true }
if ($SansRelais) { $corps.relais = $null }
elseif ($Relais) { $corps.relais = $Relais }
if ($SousDomaine) { $corps.dns = $SousDomaine }
if ($SansPlayit) { $corps.playit = $null }
elseif ($Playit) {
    $m = [regex]::Match((Get-Content $Playit -Raw), 'secret_key\s*=\s*"([0-9a-fA-F]+)"')
    if (-not $m.Success) { throw "Pas de secret_key dans $Playit" }
    $corps.playit = $m.Groups[1].Value
}

$json = ConvertTo-Json -InputObject $corps -Depth 5
$r = Invoke-RestMethod -Method Post -Uri "$Url/admin/serveur" -Headers $entetes `
    -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
Afficher $r.id $r

# Recompile « Cloudex.exe » (« Serveur Minecraft.exe » jusqu'à la version 16, « Serveurs de jeu.exe »
# jusqu'à la 29) à partir de Cloudex.cs, Nuage.cs, Serveurs.cs, Creation.cs, Joueurs.cs, Palworld.cs, Consoles.cs, Sauvegardes.cs, Box.cs, Direct.cs, Compte.cs, Canal.cs, CanalGestion.cs, CanalJoueurs.cs, Droits.cs, CanalMods.cs, MemeJoueur.cs, PackJoueur.cs, Mods.cs, Modpacks.cs, Pvp.cs, CanalPoste.cs, Mondes.cs, Installation.cs, Adresses.cs, Versions.cs, Stockage.cs, Reglages.cs, Publiee.cs, Allegement.cs, Regions.cs, Reparation.cs, Fenetre.cs, Groupes.cs et Plantage.cs.
#   -Publier : envoie ensuite cette version de l'appli dans le cloud ; chaque PC
#              la récupère tout seul au prochain lancement de l'appli.
#   -Version : numéro mis dans l'exe (aaaaMMjjHHmm), pour une version publiée sur GitHub (Versions.cs).
# Sous Linux (pwsh) : même exe Windows, fait par le compilateur de Microsoft pris à une version fixe
# (compilateur.ps1) ; il faut le runtime .NET 8 ou plus, et mono pour -Publier.
param([string]$Sortie, [switch]$Publier, [string]$Version)
# Une ressource illisible arrête tout : sinon l'exe se fabrique sans elle.
$ErrorActionPreference = 'Stop'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
if (-not $Sortie) { $Sortie = Join-Path $racine 'Cloudex.exe' }
# Compilé d'abord à côté (.tmp, jamais publié) : Cloudex peut rester ouvert pendant ce temps.
$final = $Sortie
$Sortie = $final + '.tmp'
if (-not (Test-Path (Join-Path $ici 'icone.ico'))) {
    & (Join-Path $ici 'icone.ps1')
}

$bin = Join-Path $racine 'app\bin'
# Embarque installation.json et les modules des Workers qu'il cite, sous leur chemin dans le dépôt. En gzip,
# sinon l'exe passe de 1,8 à 4,3 Mo.
$compresses = Join-Path ([IO.Path]::GetTempPath()) ('cloudex-ressources-' + $PID)
New-Item -ItemType Directory -Force -Path $compresses | Out-Null
function Ressource([string]$fichier, [string]$nom) {
    $gz = Join-Path $compresses (($nom -replace '[\\/]', '_') + '.gz')
    $octets = [IO.File]::ReadAllBytes($fichier)
    $flux = New-Object IO.Compression.GZipStream([IO.File]::Create($gz), [IO.Compression.CompressionLevel]::Optimal)
    $flux.Write($octets, 0, $octets.Length); $flux.Dispose()
    "/resource:$gz,$nom.gz"
}
$plan = [IO.File]::ReadAllText("$ici/worker/installation.json") | ConvertFrom-Json
$modules = @((Ressource "$ici/worker/installation.json" 'installation.json'), (Ressource "$ici/icone.ico" 'icone.ico'),
    (Ressource "$ici/plugin/Cloudex.jar" 'Cloudex.jar'), (Ressource "$ici/garde/Garde.jar" 'Garde.jar'), (Ressource "$ici/pvp/PVP.jar" 'PVP.jar'), (Ressource "$ici/coop/coop.js" 'coop.js'), (Ressource "$ici/worker/ooz.wasm" 'ooz.wasm'))
# Un module peut servir à deux Workers.
$cites = foreach ($w in $plan.workers) { foreach ($m in $w.modules.PSObject.Properties.Name) { "$($w.dossier)/$m" } }
foreach ($m in $cites | Select-Object -Unique) { $modules += Ressource "$racine/$m" $m }
if ($Version) {
    $fichierVersion = Join-Path $compresses 'version.txt'
    [IO.File]::WriteAllText($fichierVersion, $Version)
    $modules += "/resource:$fichierVersion,version.txt"
}
$arguments = @('/nologo', '/codepage:65001', '/target:winexe', '/optimize+', '/platform:x64',
    "/out:$Sortie", "/win32icon:$ici\icone.ico") + $modules + @(
    '/r:System.Web.Extensions.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Security.dll',
    "/r:$bin\Microsoft.Web.WebView2.Core.dll", "/r:$bin\Microsoft.Web.WebView2.WinForms.dll",
    "$ici\Cloudex.cs", "$ici\Nuage.cs", "$ici\Serveurs.cs", "$ici\Creation.cs", "$ici\Joueurs.cs", "$ici\Palworld.cs", "$ici\Consoles.cs", "$ici\Sauvegardes.cs", "$ici\Box.cs", "$ici\Direct.cs", "$ici\Compte.cs", "$ici\Canal.cs", "$ici\CanalGestion.cs", "$ici\CanalJoueurs.cs", "$ici\Droits.cs", "$ici\CanalMods.cs", "$ici\MemeJoueur.cs", "$ici\PackJoueur.cs", "$ici\Mods.cs", "$ici\Modpacks.cs", "$ici\Pvp.cs", "$ici\CanalPoste.cs", "$ici\Mondes.cs", "$ici\Installation.cs", "$ici\Adresses.cs", "$ici\Versions.cs", "$ici\Stockage.cs", "$ici\Reglages.cs", "$ici\Publiee.cs", "$ici\Allegement.cs", "$ici\Regions.cs", "$ici\Reparation.cs", "$ici\Fenetre.cs", "$ici\Groupes.cs", "$ici\Plantage.cs")
if ($env:OS -eq 'Windows_NT') { & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' $arguments }
else {
    . (Join-Path $ici 'compilateur.ps1')
    $outils = Compilateur (Join-Path $racine 'app/cache/compilateur')
    # C# 5 et pas plus : le csc de Windows doit pouvoir compiler les mêmes sources. /deterministic : mêmes
    # sources, même exe au bit près, donc rien à renvoyer aux joueurs quand l'appli n'a pas changé.
    & dotnet $outils.Csc /noconfig /nostdlib /langversion:5 /deterministic "/lib:$($outils.References)" `
        /r:mscorlib.dll /r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Net.Http.dll ($arguments -replace '\\', '/')
}
$codeCsc = $LASTEXITCODE
Remove-Item -Recurse -Force -LiteralPath $compresses
if ($codeCsc -ne 0) { exit $codeCsc }
# Windows refuse d'écraser ou d'effacer un exe qui tourne, mais accepte de le renommer : l'ancien
# part en « .ancien », effacé au prochain lancement (MajAppli.Nettoyer), comme pour une mise à jour.
if (Test-Path -LiteralPath $final) {
    try { Remove-Item -LiteralPath $final -ErrorAction Stop }
    catch { Move-Item -LiteralPath $final -Destination ($final + '.' + [DateTime]::Now.Ticks + '.ancien') }
}
Move-Item -LiteralPath $Sortie -Destination $final
$Sortie = $final

if ($Publier) {
    if ($env:OS -ne 'Windows_NT') {
        & mono $Sortie --publier-appli
        $code = $LASTEXITCODE
        Get-Content (Join-Path $racine 'app/journal-appli.txt') -Tail 2
        exit $code
    }
    $p = Start-Process -FilePath $Sortie -ArgumentList '--publier-appli' -Wait -PassThru
    Get-Content (Join-Path $racine 'app\journal-appli.txt') -Tail 2 -Encoding UTF8
    exit $p.ExitCode
}

# Recompile « Cloudex.exe » (« Serveur Minecraft.exe » jusqu'à la version 16, « Serveurs de jeu.exe »
# jusqu'à la 29) à partir de Cloudex.cs, Nuage.cs, Serveurs.cs, Creation.cs, Joueurs.cs, JoueursSotf.cs, Sotf.cs, Palworld.cs, Consoles.cs, Sauvegardes.cs, Box.cs, Direct.cs, Compte.cs, Mondes.cs, Installation.cs, Adresses.cs, Versions.cs, Stockage.cs, Reglages.cs, Publiee.cs, Allegement.cs et Regions.cs.
#   -Publier : envoie ensuite cette version de l'appli dans le cloud ; chaque PC
#              la récupère tout seul au prochain lancement de l'appli.
#   -Version : numéro mis dans l'exe (aaaaMMjjHHmm), pour une version publiée sur GitHub (Versions.cs).
param([string]$Sortie, [switch]$Publier, [string]$Version)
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
# Installation guidée : installation.json et les modules des Workers qu'il cite, embarqués sous leur
# chemin dans le dépôt (Installation.cs les envoie sur le compte Cloudflare de celui qui installe).
# En gzip (Ressources, dans Allegement.cs), sinon l'exe passe de 1,8 à 4,3 Mo.
$compresses = Join-Path ([IO.Path]::GetTempPath()) ('cloudex-ressources-' + $PID)
New-Item -ItemType Directory -Force -Path $compresses | Out-Null
function Ressource([string]$fichier, [string]$nom) {
    $gz = Join-Path $compresses (($nom -replace '[\\/]', '_') + '.gz')
    $octets = [IO.File]::ReadAllBytes($fichier)
    $flux = New-Object IO.Compression.GZipStream([IO.File]::Create($gz), [IO.Compression.CompressionLevel]::Optimal)
    $flux.Write($octets, 0, $octets.Length); $flux.Dispose()
    "/resource:$gz,$nom.gz"
}
$plan = [IO.File]::ReadAllText("$ici\worker\installation.json") | ConvertFrom-Json
$modules = @((Ressource "$ici\worker\installation.json" 'installation.json'), (Ressource "$ici\icone.ico" 'icone.ico'),
    (Ressource "$ici\plugin\Cloudex.jar" 'Cloudex.jar'), (Ressource "$ici\coop\coop.js" 'coop.js'), (Ressource "$ici\worker\ooz.wasm" 'ooz.wasm'))
foreach ($w in $plan.workers) { foreach ($m in $w.modules.PSObject.Properties.Name) {
    $modules += Ressource "$racine\$($w.dossier -replace '/', '\')\$m" "$($w.dossier)/$m"
} }
if ($Version) {
    $fichierVersion = Join-Path ([IO.Path]::GetTempPath()) 'cloudex-version.txt'
    [IO.File]::WriteAllText($fichierVersion, $Version)
    $modules += "/resource:$fichierVersion,version.txt"
}
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:x64 `
    "/out:$Sortie" `
    "/win32icon:$ici\icone.ico" $modules `
    /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Security.dll `
    "/r:$bin\Microsoft.Web.WebView2.Core.dll" "/r:$bin\Microsoft.Web.WebView2.WinForms.dll" `
    "$ici\Cloudex.cs" "$ici\Nuage.cs" "$ici\Serveurs.cs" "$ici\Creation.cs" "$ici\Joueurs.cs" "$ici\JoueursSotf.cs" "$ici\Sotf.cs" "$ici\Palworld.cs" "$ici\Consoles.cs" "$ici\Sauvegardes.cs" "$ici\Box.cs" "$ici\Direct.cs" "$ici\Compte.cs" "$ici\Mondes.cs" "$ici\Installation.cs" "$ici\Adresses.cs" "$ici\Versions.cs" "$ici\Stockage.cs" "$ici\Reglages.cs" "$ici\Publiee.cs" "$ici\Allegement.cs" "$ici\Regions.cs"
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
    $p = Start-Process -FilePath $Sortie -ArgumentList '--publier-appli' -Wait -PassThru
    Get-Content (Join-Path $racine 'app\journal-appli.txt') -Tail 2 -Encoding UTF8
    exit $p.ExitCode
}

# Fabrique « Cloudex.zip », le petit paquet (moins de 2 Mo) à envoyer aux potes.
# Il ne contient que l'appli et l'adresse du cloud, aucun secret : au premier lancement,
# l'appli demande le code d'accès d'un serveur, télécharge le reste (Java) puis
# récupère le monde quand on héberge. Le code se donne à part (serveurs.ps1 le montre).
#   -Sortie : chemin du zip (par défaut à la racine du dossier)
param([string]$Sortie)
$ErrorActionPreference = 'Stop'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
if (-not $Sortie) { $Sortie = Join-Path $racine 'Cloudex.zip' }

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('survie-gifi-paquet-' + [Guid]::NewGuid().ToString('N'))
$dossier = Join-Path $tmp 'Cloudex'
New-Item -ItemType Directory -Force (Join-Path $dossier 'app\bin'), (Join-Path $dossier 'app\ui') | Out-Null
Copy-Item (Join-Path $racine 'Cloudex.exe'), (Join-Path $racine 'LISEZ-MOI.txt') $dossier
Copy-Item (Join-Path $racine 'app\bin\*') (Join-Path $dossier 'app\bin')
Copy-Item (Join-Path $racine 'app\ui\*') (Join-Path $dossier 'app\ui') -Recurse
Get-ChildItem (Join-Path $dossier 'app\ui') -Recurse -Filter *.md | Remove-Item   # nos consignes, pas pour les joueurs
$url = Get-Content (Join-Path $racine 'app\connexion.txt') | Where-Object { $_ -like 'url=*' } | Select-Object -First 1
[IO.File]::WriteAllText((Join-Path $dossier 'app\connexion.txt'), $url + "`n")

if (Test-Path $Sortie) { Remove-Item $Sortie }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($tmp, $Sortie, 'Optimal', $false)
Remove-Item -Recurse -Force $tmp
Get-Item $Sortie | Select-Object FullName, @{ n = 'Ko'; e = { [math]::Round($_.Length / 1KB) } }

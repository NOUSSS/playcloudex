# Fabrique « Survie Lagon.zip », le petit paquet (moins de 2 Mo) à envoyer aux potes.
# Il ne contient que l'appli et sa connexion au cloud : au premier lancement, elle
# télécharge le reste (Java, playit) puis récupère le monde quand on héberge.
#   -Salon : autre salon que « principal » (tests)
#   -Sortie : chemin du zip (par défaut à la racine du dossier)
param([string]$Sortie, [string]$Salon)
$ErrorActionPreference = 'Stop'
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$racine = (Resolve-Path (Join-Path $ici '..\..')).Path
if (-not $Sortie) { $Sortie = Join-Path $racine 'Survie Lagon.zip' }

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('survie-gifi-paquet-' + [Guid]::NewGuid().ToString('N'))
$dossier = Join-Path $tmp 'Survie Lagon'
New-Item -ItemType Directory -Force (Join-Path $dossier 'app\bin'), (Join-Path $dossier 'app\ui') | Out-Null
Copy-Item (Join-Path $racine 'Serveur Minecraft.exe'), (Join-Path $racine 'LISEZ-MOI.txt') $dossier
Copy-Item (Join-Path $racine 'app\bin\*') (Join-Path $dossier 'app\bin')
Copy-Item (Join-Path $racine 'app\ui\*') (Join-Path $dossier 'app\ui')
$connexion = Get-Content (Join-Path $racine 'app\connexion.txt') | Where-Object { $_ -notlike 'salon=*' }
if (-not $Salon) { $Salon = 'principal' }
[IO.File]::WriteAllText((Join-Path $dossier 'app\connexion.txt'), (($connexion + "salon=$Salon") -join "`n") + "`n")

if (Test-Path $Sortie) { Remove-Item $Sortie }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($tmp, $Sortie, 'Optimal', $false)
Remove-Item -Recurse -Force $tmp
Get-Item $Sortie | Select-Object FullName, @{ n = 'Ko'; e = { [math]::Round($_.Length / 1KB) } }

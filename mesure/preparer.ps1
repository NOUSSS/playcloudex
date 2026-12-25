# Windows PowerShell 5.1 (.NET Framework) : la vraie appli pose le serveur PvP (ServeurPvp.Installer), et donne ses réglages de Java.
param([string]$Appli, [string]$Modele, [string]$Reglages)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$a = [Reflection.Assembly]::LoadFrom($Appli); $tout = [Reflection.BindingFlags]'Static,Public,NonPublic'
New-Item -ItemType Directory -Force $Modele | Out-Null
$pas = [Action[string, long, long]] { param($t, $f, $n) }
try { $a.GetType('Cloudex.ServeurPvp').GetMethod('Installer', $tout).Invoke($null, [object[]]@($Modele, 'Essai', $pas, [Threading.CancellationToken]::None)) }
catch { $e = $_.Exception; while ($e) { Write-Host $e.GetType().FullName $e.Message $e.StackTrace; $e = $e.InnerException }; throw }
Set-Content -Encoding ascii (Join-Path $Modele 'eula.txt') 'eula=true'
$j = $a.GetType('Cloudex.Performances').GetField('ArgumentsJava', $tout).GetRawConstantValue()
[IO.File]::WriteAllText($Reglages, "-Xms512M -Xmx2G $j")
Get-ChildItem $Modele -Recurse -File | ForEach-Object { '{0,10} {1}' -f $_.Length, $_.FullName.Substring($Modele.Length) }

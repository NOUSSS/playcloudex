# Le compilateur C# de Microsoft (Roslyn) et les assemblies de référence de .NET Framework, pour
# compiler l'appli sous Linux (compiler.ps1). Pris sur NuGet à une version fixe vérifiée par son sha256
# et gardés dans le dossier donné : l'exe ne dépend pas de ce qui est installé sur la machine.
# Références de la 4.7.1 et pas d'après : à partir de la 4.7.2, System.IO.Compression y porte le numéro
# 4.2.0.0, que l'exe demanderait à la place du 4.0.0.0 que demande celui compilé par Windows.
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'prendre.ps1')
function Compilateur([string]$dossier) {
    $ErrorActionPreference = 'Stop'
    $paquets = @(
        @('microsoft.net.compilers.toolset', '4.11.0', 'db165c75f0d0386d078d01448f96c93f8222320633e4fe828f5d1bf8c99b7d6f'),
        @('microsoft.netframework.referenceassemblies.net471', '1.0.3', '2d1662724b3794992640c59bfceb2f010e62a3bdb581a626d1b6d7bd5149d575')
    )
    $chemins = foreach ($p in $paquets) {
        $nom, $version, $sha = $p
        $ici = Join-Path $dossier "$nom-$version"
        if (-not (Test-Path $ici)) {
            # Dézippé à côté puis renommé : un téléchargement coupé ne laisse pas un dossier à moitié plein.
            $tmp = "$ici.$PID"
            New-Item -ItemType Directory -Force $tmp | Out-Null
            Prendre "https://api.nuget.org/v3-flatcontainer/$nom/$version/$nom.$version.nupkg" $sha "$tmp.zip"
            [IO.Compression.ZipFile]::ExtractToDirectory("$tmp.zip", $tmp)
            Remove-Item "$tmp.zip"
            Move-Item $tmp $ici
        }
        $ici
    }
    return @{ Csc = "$($chemins[0])/tasks/netcore/bincore/csc.dll"; References = "$($chemins[1])/build/.NETFramework/v4.7.1" }
}

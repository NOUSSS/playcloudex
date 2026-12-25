param($Lot)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$r = (Resolve-Path "$PSScriptRoot/..").Path; $t = [IO.Path]::GetFullPath("$env:RUNNER_TEMP/m"); New-Item $t, "$t\mf" -ItemType Directory -Force | Out-Null
git -C $r worktree add -q --detach "$t\s-avant" 157fc29
$env:MF = "$t\mf"; Push-Location $env:MF; npm init -y | Out-Null; npm install --silent --no-fund --no-audit miniflare@4 | Out-Null; Pop-Location
$workers = [ordered]@{ avant = "$t\s-avant\app\src\worker"; actuel = "$r\app\src\worker"; candidat = "$PSScriptRoot\candidat"; va = "$PSScriptRoot\va"; vb = "$PSScriptRoot\vb" }
if ($Lot -eq 'micro') {
    node "$PSScriptRoot\monde.mjs" "$t\w" 2
    $env:CANDIDAT = "$PSScriptRoot\candidat.js"; $env:ETAPES = 'rien gz1 leger conforme1 conformeL actuel fluxNode parBouts gz1 actuel fluxNode'
    node "$PSScriptRoot\micro.mjs" "$t\w\world\region\r.0.0.mca" 5
} else {
    $env:TOURS = 8; $env:SONDE = 1
    foreach ($gc in "") { $env:GC = $gc; foreach ($guidee in "") { $env:CALCUL_A_PART = $guidee; foreach ($w in $workers.Keys) { foreach ($cas in 'normal', 'trois-quarts') {
        Write-Host "$w$(if ($gc) { ', ramassage forcé' })$(if ($guidee) { ', guidée' }) : $((node "$PSScriptRoot\memoire.mjs" $workers[$w] $cas 2>&1 | Select-Object -Last 1))"
    } } } }
}

param($Nom, $Appli, $Worker, $Paper, $Java)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$r = (Resolve-Path "$PSScriptRoot/..").Path; $t = [IO.Path]::GetFullPath("$env:RUNNER_TEMP/m"); New-Item $t -ItemType Directory -Force | Out-Null
. "$r/app/src/prendre.ps1"
Prendre 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4258.31/microsoft.web.webview2.1.0.4258.31.nupkg' '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9' "$t/wv.zip"
Expand-Archive "$t/wv.zip" "$t/wv"
$sources = @{ sans = $r; avant = "$t\s-avant"; avec = "$t\s-avec" }
git -C $r worktree add -q --detach $sources.avant 157fc29; git -C $r worktree add -q --detach $sources.avec d5fa9e3
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($v in 'avant', 'avec', 'sans') {
    New-Item "$($sources[$v])\app\bin", "$t\$v" -ItemType Directory -Force | Out-Null
    Copy-Item "$t/wv/lib/net462/*.dll", "$t/wv/runtimes/win-x64/native/WebView2Loader.dll" "$($sources[$v])\app\bin"
    & "$($sources[$v])\app\src\compiler.ps1" -Sortie "$t\$v\Cloudex.exe" | Out-Null
    if (-not (Test-Path "$t\$v\Cloudex.exe")) { throw "$v ne compile pas" }
}
$ref = '/r:System.Web.Extensions.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
& $csc /nologo /optimize+ /codepage:65001 /langversion:5 $ref "/out:$t\Mesure.exe" "$PSScriptRoot\Mesure.cs" "$r\app\src\tests\essai-commun.cs"; if ($LASTEXITCODE) { throw 'Mesure' }
function Servir([string]$w, [int]$port, [string]$bancs) {
    $s = $sources[$w]; $c = ([Uri]"$bancs\app\src\tests\wasm-loader.mjs").AbsoluteUri; $u = ([Uri]"$s\app\src\worker\cloudex-serveurs.js").AbsoluteUri
    $p = Start-Process node "--import $c `"$bancs\app\src\tests\worker-local.mjs`" $port $u" -PassThru -NoNewWindow
    for ($i = 0; -not (Test-Connection 127.0.0.1 -TcpPort $port -Quiet); $i++) { if ($i -eq 100) { throw 'Worker muet' }; Start-Sleep -Milliseconds 200 }
    $p
}
$rates = @()
$env:MF = "$t\mf"; New-Item $env:MF -ItemType Directory | Out-Null; Push-Location $env:MF; npm init -y | Out-Null; npm install --silent --no-fund --no-audit miniflare@4 | Out-Null; Pop-Location
$env:MUTER = "$PSScriptRoot\muter.mjs"
& $csc /nologo /optimize+ /codepage:65001 /langversion:5 $ref "/out:$t\Bench.exe" "$PSScriptRoot\Bench.cs"; if ($LASTEXITCODE) { throw 'Bench' }
$n, $reps, $tours, $touchees = $Nom -split ','
$m = "$t\m0"; node "$PSScriptRoot\monde.mjs" $m ([Math]::Max([int]$n, [int]$touchees)); $port = 20300; $env:TOUCHEES = $touchees
foreach ($tour in 1..$tours) { foreach ($v in 'avant', 'sans') {
    $port++; $c = "$t\c$port"; Copy-Item $m $c -Recurse; Copy-Item "$m-region.json" "$c-region.json"
    $p = Start-Process node "`"$PSScriptRoot\workerd.mjs`" $port `"$($sources[$v])\app\src\worker`"" -PassThru -NoNewWindow
    for ($i = 0; -not (Test-Connection 127.0.0.1 -TcpPort $port -Quiet); $i++) { if ($i -eq 150) { throw 'workerd muet' }; Start-Sleep -Milliseconds 200 }
    $env:ETIQ = "$v "; & "$t\Bench.exe" "$t\$v\Cloudex.exe" $port $c $n $n $reps 50 50 1250000; if ($LASTEXITCODE) { $rates += "$v" }
    Stop-Process $p -Force; Get-Process workerd -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1; Remove-Item $c -Recurse -Force
} }
if ($rates) { throw "en échec : $($rates -join ', ')" }

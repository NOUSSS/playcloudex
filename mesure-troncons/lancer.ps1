param($Quoi, $Appli = 'apres', $Paper, $Java, $Guidee = '')
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$r = (Resolve-Path "$PSScriptRoot/..").Path; $t = [IO.Path]::GetFullPath("$env:RUNNER_TEMP/m"); New-Item $t -ItemType Directory -Force | Out-Null
. "$r/app/src/prendre.ps1"
Prendre 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4258.31/microsoft.web.webview2.1.0.4258.31.nupkg' '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9' "$t/wv.zip"
Expand-Archive "$t/wv.zip" "$t/wv"
$source = $r; if ($Appli -eq 'avant') { $source = "$t\avant"; git -C $r worktree add -q --detach $source 95bd8b0 }   # la PR 82
New-Item "$source\app\bin", "$t\exe" -ItemType Directory -Force | Out-Null
Copy-Item "$t/wv/lib/net462/*.dll", "$t/wv/runtimes/win-x64/native/WebView2Loader.dll" "$source\app\bin"
& "$source\app\src\compiler.ps1" -Sortie "$t\exe\Cloudex.exe" | Out-Null
if (-not (Test-Path "$t\exe\Cloudex.exe")) { throw 'Cloudex ne compile pas' }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'; $tests = "$r\app\src\tests"; $charger = ([Uri]"$tests\wasm-loader.mjs").AbsoluteUri
$ref = '/r:System.Web.Extensions.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
function Compiler($nom, $fichiers) { & $csc /nologo /optimize+ /codepage:65001 /langversion:5 $ref "/out:$t\exe\$nom.exe" $fichiers; if ($LASTEXITCODE) { throw $nom } }
function Attendre([int]$port) { for ($i = 0; -not (Test-Connection 127.0.0.1 -TcpPort $port -Quiet); $i++) { if ($i -eq 150) { throw 'Worker muet' }; Start-Sleep -Milliseconds 200 } }
$rates = @()
if ($Quoi -eq 'essais') {
    $p = Start-Process node "--import $charger `"$tests\worker-local.mjs`" 20001 $(([Uri]"$r\app\src\worker\cloudex-serveurs.js").AbsoluteUri)" -PassThru -NoNewWindow; Attendre 20001
    Compiler 'essai-envoi-difference' "$tests\essai-envoi-difference.cs", "$tests\essai-commun.cs"
    & "$t\exe\essai-envoi-difference.exe" "$t\exe\Cloudex.exe" 20001 "$t\envoi"; if ($LASTEXITCODE) { $rates += 'envoi-difference' }
    $p | Stop-Process -Force
} else {
    netsh interface tcp set global autotuninglevel=disabled | Out-Null   # sinon la boucle locale avale un envoi entier d'un coup
    $env:MF = "$t\mf"; New-Item $env:MF -ItemType Directory | Out-Null; Push-Location $env:MF; npm init -y | Out-Null; npm install --silent --no-fund --no-audit miniflare@4 | Out-Null; Pop-Location
    $j = [Environment]::GetEnvironmentVariable($Java); if (-not $j) { throw "pas de $Java ici" }
    $papers = @{ '26.2-135' = 'ef3dbc68b013deafdbbee3bebf1ba351671ebcda94a8f136809b7532d5ba2fe1'; '1.21.11-133' = '2b1e11c038d4ea44d7932c3bbd00c41b120f7e5b7824dd008fdc4dd18e5e8db1' }
    $d = "$t\paper"; New-Item $d -ItemType Directory | Out-Null
    Invoke-WebRequest "https://fill-data.papermc.io/v1/objects/$($papers[$Paper])/paper-$Paper.jar" -OutFile "$d/paper.jar" -UserAgent 'mesure'
    if ((Get-FileHash "$d/paper.jar").Hash -ne $papers[$Paper]) { throw 'paper.jar' }
    Set-Content "$d/eula.txt" 'eula=true'
    Set-Content "$d/server.properties" "server-port=25777`nserver-ip=127.0.0.1`nonline-mode=false`nlevel-seed=42`nview-distance=4"
    Set-Content "$d/spigot.yml" "settings:`n  timeout-time: 900`n  restart-on-crash: false"
    $env:CALCUL_A_PART = $Guidee
    $p = Start-Process node "`"$PSScriptRoot\vif-worker.mjs`" 20200 `"$source\app\src\worker`"" -PassThru -NoNewWindow; Attendre 20200
    Compiler 'Vif' "$PSScriptRoot\Vif.cs", "$tests\essai-commun.cs"
    Write-Host "== vrai Paper $Paper, appli $Appli$(if ($Guidee) { ', installation guidée' })"
    & "$t\exe\Vif.exe" "$t\exe\Cloudex.exe" "$j\bin\java.exe" $d 20200 8 "$t\pc2" "$t\etapes"; if ($LASTEXITCODE) { $rates += 'jeu' }
    $p | Stop-Process -Force; Get-Process workerd, java -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($Appli -eq 'apres') {
        Compiler 'hasard' "$PSScriptRoot\hasard.cs"
        $vraies = 0..4 | ForEach-Object { "$t\etapes\$_>$t\etapes\$($_ + 1)" }
        foreach ($g in 1..4) {
            & "$t\exe\hasard.exe" faire "$t\exe\Cloudex.exe" "$t\h$g" $g 50 @(if ($g -eq 1) { $vraies }) "$t\etapes\5"
            node --import $charger "$PSScriptRoot\hasard.mjs" "$r\app\src\worker\regions.js" "$t\h$g" $g
            & "$t\exe\hasard.exe" relire "$t\exe\Cloudex.exe" "$t\h$g"; Remove-Item "$t\h$g" -Recurse -Force
        }
    }
}
if ($rates) { throw "en échec : $($rates -join ', ')" }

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
if ($Nom -eq 'vitesse') {
    & "$t\Mesure.exe" sha
    # À tour de rôle : la machine change d'allure d'une minute à l'autre.
    foreach ($tour in 1, 2) { foreach ($v in 'avant', 'avec', 'sans') { & "$t\Mesure.exe" vitesse $v "$t\$v\Cloudex.exe" "$t\v" 60 5 5 } }
    & "$env:JAVA_HOME_21_X64\bin\javac.exe" -encoding UTF-8 -d "$t\cls" "$PSScriptRoot\Tenu.java"
    & "$t\Mesure.exe" tenu "$env:JAVA_HOME_21_X64\bin\java.exe" "$t\cls" "$t\tenu"
    $port = 20100
    foreach ($k in @('sans', 'sans', 'sans'), @('avant', 'sans', 'avant'), @('sans', 'avant', 'sans')) {
        $a, $w, $b = $k; $port++   # appli, Worker, bancs
        $p = Servir $w $port $sources.sans
        Copy-Item "$t\$a\Cloudex.exe" (New-Item "$t\e$port" -ItemType Directory).FullName
        & $csc /nologo /codepage:65001 /langversion:5 $ref "/out:$t\e$port\e.exe" "$($sources[$b])\app\src\tests\essai-envoi-difference.cs" "$($sources[$b])\app\src\tests\essai-commun.cs"
        Write-Host "== essai-envoi-difference : appli $a, Worker $w"
        & "$t\e$port\e.exe" "$t\e$port\Cloudex.exe" $port "$t\e$port\t" | Where-Object { $_ -notmatch '^OK ' }; if ($LASTEXITCODE) { $rates += "$a-$w" }
        $p | Stop-Process -Force
    }
} else {
    $j = [Environment]::GetEnvironmentVariable($Java); if (-not $j) { throw "pas de $Java ici" }
    $papers = @{ '26.2-135' = 'ef3dbc68b013deafdbbee3bebf1ba351671ebcda94a8f136809b7532d5ba2fe1'; '1.21.11-133' = '2b1e11c038d4ea44d7932c3bbd00c41b120f7e5b7824dd008fdc4dd18e5e8db1' }
    $d = "$t\paper"; New-Item $d -ItemType Directory | Out-Null
    Invoke-WebRequest "https://fill-data.papermc.io/v1/objects/$($papers[$Paper])/paper-$Paper.jar" -OutFile "$d/paper.jar" -UserAgent 'mesure'
    if ((Get-FileHash "$d/paper.jar").Hash -ne $papers[$Paper]) { throw 'paper.jar' }
    Set-Content "$d/eula.txt" 'eula=true'
    Set-Content "$d/server.properties" "server-port=25777`nserver-ip=127.0.0.1`nonline-mode=false`nlevel-seed=42`nview-distance=4"
    Set-Content "$d/spigot.yml" "settings:`n  timeout-time: 900`n  restart-on-crash: false"
    $p = Servir $Worker 20200 $sources.sans
    Write-Host "== vrai Paper $Paper, appli $Appli, Worker $Worker"
    & "$t\Mesure.exe" jeu "$t\$Appli\Cloudex.exe" "$j\bin\java.exe" $d 20200 9; if ($LASTEXITCODE) { $rates += 'jeu' }
    $p | Stop-Process -Force
}
if ($rates) { throw "en échec : $($rates -join ', ')" }

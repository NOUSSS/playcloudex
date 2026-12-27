# Machine jetable : vrai Paper et vrai Geyser sous Windows, ancien et nouveau plugin entrelacés.
param([string]$quoi)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $env:PYTHONIOENCODING = 'utf-8'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$r = (Resolve-Path "$PSScriptRoot\..").Path; $t = "$env:RUNNER_TEMP\g"; $s = "$t\srv"
New-Item -ItemType Directory -Force "$s\plugins\Geyser-Spigot", "$t\bot" | Out-Null
function Prendre($url, $f, $sha) { Invoke-WebRequest $url -OutFile $f; if ($sha -and (Get-FileHash $f).Hash -ne $sha) { throw "empreinte $f" } }
$env:JAVA_HOME = $env:JAVA_HOME_25_X64
if (-not $env:JAVA_HOME) {
    $a = (Invoke-RestMethod 'https://api.adoptium.net/v3/assets/latest/25/hotspot?os=windows&architecture=x64&image_type=jre')[0].binary.package
    Prendre $a.link "$t\jre.zip" $a.checksum; Expand-Archive "$t\jre.zip" "$t\jre"; $env:JAVA_HOME = (Get-ChildItem "$t\jre" -Directory)[0].FullName
}
Set-Location "$t\bot"; npm init -y | Out-Null; npm install --no-audit --no-fund mineflayer@4.39.1 | Out-Null; $env:MODULES = "$t\bot"
python -m pip install -q psutil; if ($LASTEXITCODE) { throw 'psutil' }
Prendre 'https://fill-data.papermc.io/v1/objects/4f241ca112ac83c862ef6ccb06fa9b6f89a2e65a3ca20d0d3e0ab90815683a80/paper-26.3-278.jar' "$s\server.jar" '4f241ca112ac83c862ef6ccb06fa9b6f89a2e65a3ca20d0d3e0ab90815683a80'
foreach ($g in @('geyser', '2.13.0', '1358', 'Geyser-Spigot'), @('floodgate', '2.2.5', '143', 'floodgate-spigot')) {
    $b = Invoke-RestMethod "https://download.geysermc.org/v2/projects/$($g[0])/versions/$($g[1])/builds/$($g[2])"
    Prendre "https://download.geysermc.org/v2/projects/$($g[0])/versions/$($g[1])/builds/$($g[2])/downloads/spigot" "$s\plugins\$($g[3]).jar" $b.downloads.spigot.sha256
}
Prendre 'https://hangarcdn.papermc.io/plugins/ViaVersion/ViaVersion/versions/5.13.2/PAPER/ViaVersion-5.13.2.jar' "$s\plugins\ViaVersion.jar" '76868b1f77c0dfafe844120ff8048e26f899b21e3e8e1653111e4ffdff7cf67e'
Prendre 'https://hangarcdn.papermc.io/plugins/ViaVersion/ViaBackwards/versions/5.13.2/PAPER/ViaBackwards-5.13.2.jar' "$s\plugins\ViaBackwards.jar" '160582b694ceb3353bcaec726bab11570c52b5349e5dec457f2ce8263c00dc85'
Set-Content "$s\eula.txt" 'eula=true'
Set-Content "$s\server.properties" "server-port=26405`nserver-ip=127.0.0.1`nonline-mode=false`nwhite-list=false`nview-distance=10`nlevel-seed=1"
Copy-Item "$r\mesure\config.yml" "$s\plugins\Geyser-Spigot\config.yml"
cmd /c "git -C `"$r`" show origin/main:app/src/plugin/Cloudex.jar > `"$t\vieux.jar`""; Copy-Item "$r\app\src\plugin\Cloudex.jar" "$t\neuf.jar"
Get-FileHash "$t\vieux.jar", "$t\neuf.jar" | ForEach-Object { Write-Host $_.Hash (Get-Item $_.Path).Length $_.Path }
$c = Get-CimInstance Win32_Processor; Write-Host (Get-CimInstance Win32_OperatingSystem).Caption, $c.Name, $c.NumberOfLogicalProcessors
function Lancer($jar, $nom, $coeurs = 4, $charge = 0) { Copy-Item "$t\$jar.jar" "$s\plugins\Cloudex.jar" -Force; python "$r\mesure\lancer.py" $s $nom $coeurs $charge }
function Serie($nom, $n, $coeurs, $charge) { foreach ($i in 1..$n) { $o = 'vieux', 'neuf'; if ($i % 2 -eq 0) { $o = 'neuf', 'vieux' }; foreach ($q in $o) { Lancer $q "$nom-$q-$i" $coeurs $charge } } }
Write-Host '== préparation'; Lancer 'vieux' 'prep1'; Write-Host '== mesures'
Copy-Item "$r\mesure\prio.jar" "$t\p5.jar"; Copy-Item "$r\mesure\prio.jar" "$t\p3.jar"
$c, $h, $n = switch ($quoi.Substring(0, 2)) { 'c4' { 4, 0, 3 } 'c2' { 2, 0, 2 } 'sa' { 4, 6, 1 } }
$env:LIMITE = 200
foreach ($i in 1..$n) { $o = 'vieux', 'neuf', 'p5', 'p3'; if ($i % 2 -eq 0) { [array]::Reverse($o) }
    foreach ($q in $o) { $env:GEYSER_PRIO = $q.Substring(1); Lancer $q "$($quoi.Substring(0, 2))-$q-$i" $c $h } }
exit 0

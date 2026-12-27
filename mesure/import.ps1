# Import d'un vrai monde par la vraie appli, avec le vrai Paper, sous Windows : avant (origin/main) et après.
param([string]$Cas)
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$W = "$env:RUNNER_TEMP\m"; $env:PYTHONUTF8 = '1'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Prendre($u, $f, $sha) { Invoke-WebRequest $u -OutFile $f -UserAgent 'cloudex-tests'; if ($sha -and (Get-FileHash $f).Hash -ne $sha) { throw $f } }
New-Item "$W\dl", "$W\dll" -ItemType Directory -Force | Out-Null
Prendre 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4258.31/microsoft.web.webview2.1.0.4258.31.nupkg' "$W\dl\w.zip" '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9'
Prendre 'https://github.com/adoptium/temurin25-binaries/releases/download/jdk-25.0.4.1%2B1/OpenJDK25U-jre_x64_windows_hotspot_25.0.4.1_1.zip' "$W\dl\j.zip" '4c95451cea98556def2c54f7782933f52a26d4a36bd85e1d59f0364464828b07'
Expand-Archive "$W\dl\w.zip" "$W\dll"; Expand-Archive "$W\dl\j.zip" "$W\java"
$java = (Get-ChildItem "$W\java")[0].FullName
$versions = if ($Cas -eq 'temps') { @('1.21.11') } else { @('1.16.5', '1.20.4') }
$liste = (Invoke-RestMethod 'https://piston-meta.mojang.com/mc/game/version_manifest_v2.json').versions
$gen = foreach ($v in $versions) {
  $s = (Invoke-RestMethod ($liste | Where-Object id -eq $v).url).downloads.server
  Invoke-WebRequest $s.url -OutFile "$W\dl\$v.jar"; if ((Get-FileHash "$W\dl\$v.jar" -Algorithm SHA1).Hash -ne $s.sha1) { throw $v }
  $env:ATTENTE = '70'
  Start-Process python "-X utf8 -I `"$PWD\mesure\generer.py`" $v `"$env:JAVA_HOME_21_X64\bin\java.exe`" `"$W\g-$v`" $(23000 + $versions.IndexOf($v)) `"$W\dl\$v.jar`"" -PassThru -NoNewWindow
}
git worktree add --detach "$W\src-avant" origin/main; Copy-Item $PWD "$W\src-para" -Recurse; Copy-Item mesure\Mondes-parallele.cs "$W\src-para\app\src\Mondes.cs" -Force
foreach ($v in @('avant', "$W\src-avant"), @('apres', "$PWD"), @('para', "$W\src-para")) {
  $s = $v[1]; New-Item "$s\app\bin", "$W\$($v[0])\app" -ItemType Directory -Force | Out-Null; Copy-Item "$W\dll\lib\net462\*.dll" "$s\app\bin"
  & "$s\app\src\compiler.ps1" -Sortie "$W\$($v[0])\Cloudex.exe" | Out-Host
  if (-not (Test-Path "$W\$($v[0])\Cloudex.exe")) { throw $v[0] }
  Copy-Item "$W\dll\lib\net462\*.dll" "$W\$($v[0])"; Copy-Item $java "$W\$($v[0])\app\java" -Recurse
  & $csc /nologo /codepage:65001 "/out:$W\$($v[0])\import.exe" mesure\import.cs; if ($LASTEXITCODE) { throw 'import.cs' }
}
$p = Invoke-RestMethod 'https://fill.papermc.io/v3/projects/paper/versions/26.3/builds/latest' -UserAgent 'cloudex-tests'
$d = $p.downloads.'server:default'; New-Item "$W\modele" -ItemType Directory | Out-Null; Prendre $d.url "$W\modele\server.jar" $d.checksums.sha256
Write-Host "Paper 26.3 build $($p.id) $($p.channel)"
Push-Location "$W\modele"; & "$java\bin\java.exe" '-Dpaperclip.patchonly=true' -jar server.jar | Select-Object -Last 2; Pop-Location
$gen | Wait-Process -Timeout 400
function Empreinte($m) { (Get-ChildItem $m -Recurse -File | Sort-Object FullName | ForEach-Object { "$($_.FullName) $($_.Length) $($_.LastWriteTimeUtc.Ticks) $((Get-FileHash $_.FullName).Hash)" }) -join "`n" }
function Importer($e, $n, $m, $annuler) {
  $s = "$W\s-$e-$n"; if (Test-Path $s) { Remove-Item $s -Recurse -Force }; Copy-Item "$W\modele" $s -Recurse
  $a = Empreinte $m; $l = & "$W\$e\import.exe" "$W\$e\Cloudex.exe" $m $s 26.3 @annuler; $b = Empreinte $m
  $j = "$(Get-Content "$s\logs\latest.log" -Raw -ErrorAction SilentlyContinue)"
  $pret = [regex]::Match($j, 'Done \([\d.]+s').Value
  Write-Host "$e $n $l ; original $(if ($a -eq $b) { 'intact' } else { 'TOUCHE' }) ; pause sautée $($j -match 'delay disabled') ; $pret"
  if ($a -ne $b) { $script:mal++ }
  $s
}
$mal = 0
if ($Cas -eq 'temps') {
  foreach ($i in 1..5) { foreach ($e in 'avant', 'apres') { $s = Importer $e "1.21.11" "$W\g-1.21.11\world" @() } }
  python -I mesure\reperes.py "$W\g-1.21.11\world"; python -I mesure\reperes.py "$W\s-avant-1.21.11\world"; python -I mesure\reperes.py "$W\s-apres-1.21.11\world"
} else {
  foreach ($v in $versions) {
    foreach ($e in 'avant', 'apres') { $s = Importer $e $v "$W\g-$v\world" @() ; python -I mesure\reperes.py "$s\world" }
    # Relancé comme un hébergement, sans l'option : plus rien à convertir.
    Push-Location $s; $h = 'stop' | & "$java\bin\java.exe" -Xmx2G -jar server.jar --nogui; Pop-Location
    $pret = [regex]::Match(($h -join ' '), 'Done \([\d.]+s').Value
    Write-Host "hébergement ensuite : $(@($h -match 'migration|Starting upgrade').Count) ligne de conversion ; $pret"
  }
  $s = Importer 'apres' '1.16.5' "$W\g-1.16.5\world" @('3')
  foreach ($k in 1..8) { foreach ($x in '', '\DIM-1', '\DIM1') { New-Item "$W\fab\$k$x\region" -ItemType Directory -Force | Out-Null; Copy-Item "$W\g-1.20.4\world$x\region\*.mca" "$W\fab\$k$x\region" } }
  Write-Host "$((Get-ChildItem "$W\fab" -Recurse -File | Measure-Object Length -Sum).Sum / 1MB) Mo, $env:NUMBER_OF_PROCESSORS fils"
  foreach ($e in 'avant', 'para') { & $csc /nologo "/out:$W\$e\solo.exe" mesure\solo.cs }
  foreach ($i in 1..5) { foreach ($e in 'avant', 'para') { "$e $(& "$W\$e\solo.exe" "$W\$e\Cloudex.exe" "$W\fab")" } }
}
exit $mal

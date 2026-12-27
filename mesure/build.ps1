# Machine jetable de GitHub seulement. $env:QUOI : temps, cas ou gene.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; $PSNativeCommandUseErrorActionPreference = $false; [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$r = (Resolve-Path "$PSScriptRoot\..").Path; $t = "$env:RUNNER_TEMP\t"; $src = "$r\app\src"; $csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'; $script:rates = @(); $script:port = 22000
New-Item -ItemType Directory -Force $t | Out-Null
function Titre($x) { Write-Host "`n=== $x ($(Get-Date -Format HH:mm:ss))" }
$o = Get-CimInstance Win32_OperatingSystem; $c = Get-CimInstance Win32_Processor | Select-Object -First 1; Write-Host "$($o.Caption) $($o.Version) ; $($c.Name) ; $env:NUMBER_OF_PROCESSORS fils ; $([int]($o.TotalVisibleMemorySize / 1MB)) Go ; Defender en temps réel : $((Get-MpComputerStatus -ErrorAction SilentlyContinue).RealTimeProtectionEnabled)"
& "$src\publier-github.ps1" -Sortie "$t\v" | Out-Null; Expand-Archive "$t\v\Cloudex.zip" "$t\zip"; Copy-Item "$t\zip\Cloudex\Cloudex.exe" "$t\apres.exe"
git -C $r worktree add -q "$t\main" $env:ANCIEN; if ($LASTEXITCODE) { throw 'ancien code' }; New-Item -ItemType Directory -Force "$t\main\app\bin" | Out-Null; Copy-Item "$r\app\bin\*" "$t\main\app\bin" -Recurse -Force; & "$t\main\app\src\compiler.ps1" -Sortie "$t\avant.exe" | Out-Null
& $csc /nologo /codepage:65001 /langversion:5 /platform:x64 /r:System.Windows.Forms.dll "/out:$t\banc.exe" "$PSScriptRoot\banc.cs"; if ($LASTEXITCODE) { throw 'banc' }
New-Item -ItemType Directory -Force "$t\steamapps\common\jeu" | Out-Null; & $csc /nologo /codepage:65001 /optimize+ /platform:x64 /r:System.Windows.Forms.dll "/out:$t\jeu.exe" "$PSScriptRoot\jeu.cs"; if ($LASTEXITCODE) { throw 'jeu' }; Copy-Item "$t\jeu.exe" "$t\steamapps\common\jeu\jeu.exe"; $env:JEU = "$t\steamapps\common\jeu\jeu.exe"
function Prendre2($u, $h, $f) { New-Item -ItemType Directory -Force (Split-Path $f) | Out-Null; Invoke-WebRequest $u -OutFile $f -UserAgent 'mesure/1.0'; if ((Get-FileHash $f).Hash -ne $h) { throw "empreinte de $f" } }
$n = "$t\neuf"; $fill = 'https://fill-data.papermc.io/v1/objects'; $hangar = 'https://hangarcdn.papermc.io/plugins'
$h7 = '7b1ede07ecd07adea3b6fa1f6438a4e05c9ad7884306f9f91529e702be66c425'; $h8 = '4f241ca112ac83c862ef6ccb06fa9b6f89a2e65a3ca20d0d3e0ab90815683a80'
Prendre2 "$fill/$h7/paper-26.3-277.jar" $h7 "$n\serveurs\essai\server.jar"; Copy-Item "$n\serveurs\essai\server.jar" "$t\277.jar"
Prendre2 "$fill/$h8/paper-26.3-278.jar" $h8 "$n\app\cache\paper\$h8.jar"
Prendre2 "$hangar/ViaVersion/ViaVersion/versions/5.13.2/PAPER/ViaVersion-5.13.2.jar" '76868b1f77c0dfafe844120ff8048e26f899b21e3e8e1653111e4ffdff7cf67e' "$n\serveurs\essai\plugins\ViaVersion.jar"
Prendre2 "$hangar/ViaVersion/ViaBackwards/versions/5.13.2/PAPER/ViaBackwards-5.13.2.jar" '160582b694ceb3353bcaec726bab11570c52b5349e5dec457f2ce8263c00dc85' "$n\serveurs\essai\plugins\ViaBackwards.jar"
Prendre2 "$hangar/pop4959/Chunky/versions/1.5.123/PAPER/Chunky-Paper-1.5.123.jar" '3666cb5fe003a977db0d4acc3519584d3a08f3ddb2d0dd9f92e99ca54e58dc3b' "$n\serveurs\essai\plugins\Chunky.jar"
[IO.File]::WriteAllText("$n\serveurs\essai\eula.txt", "eula=true`n"); [IO.File]::WriteAllText("$n\serveurs\essai\server.properties", "server-port=25005`nserver-ip=127.0.0.1`nonline-mode=false`n")

Titre 'monde neuf'; Push-Location "$n\serveurs\essai"; cmd /c "(ping -n 75 127.0.0.1 >nul & echo stop) | ""$t\zip\Cloudex\app\java\bin\java.exe"" -Xmx2G -jar server.jar nogui" | Select-String 'Done \(' | Out-Host; Pop-Location; if (-not (Test-Path "$n\serveurs\essai\world\level.dat")) { throw 'pas de monde' }; Remove-Item "$n\serveurs\essai\logs" -Recurse

# Un PC : l'appli du zip, l'exe choisi, et les serveurs du modèle. robocopy garde les dates ; il décompresse les caches, Windows les recompresse.
function Copier($de, $vers) { robocopy $de $vers /E /COPY:DAT /DCOPY:DAT /NFL /NDL /NJH /NJS /NP | Out-Null; if ($LASTEXITCODE -ge 8) { throw 'robocopy' }; $global:LASTEXITCODE = 0
  Get-ChildItem $vers -Recurse -Filter *.aot | ForEach-Object { compact /c /a /exe:lzx $_.FullName | Out-Null } }
function PC($exe, $p, $modele) {
  if (Test-Path $p) { Remove-Item $p -Recurse -Force }; Copier "$t\zip\Cloudex" $p; Copier $modele $p; Copy-Item "$t\$exe.exe" "$p\Cloudex.exe" -Force; Copy-Item "$t\banc.exe" $p; Copy-Item "$p\app\bin\*.dll" $p; Remove-Item "$p\serveurs\essai\logs", "$p\app\journal-appli.txt" -Recurse -Force -ErrorAction SilentlyContinue
  $e = @{ 'app\version-appli.txt' = '100'; 'app\moi.json' = '{"pseudo":"Tom"}'; 'app\serveurs.json' = '{"dernier":"essai","serveurs":[{"id":"essai","nom":"Essai","code":"ESSAI"}]}' }
  foreach ($k in $e.Keys) { [IO.File]::WriteAllText("$p\$k", $e[$k]) } }
function Banc($p, $cas, [scriptblock]$pendant) {
  $script:port++; [IO.File]::WriteAllText("$p\app\connexion.txt", "url=http://127.0.0.1:$script:port"); New-Item -ItemType Directory -Force "$p\app\serveurs\essai" | Out-Null
  $w = Start-Process node "--import $(([Uri]"$src\tests\wasm-loader.mjs").AbsoluteUri) $PSScriptRoot\worker.mjs $script:port $(([Uri]"$src\worker\cloudex-serveurs.js").AbsoluteUri)" -PassThru -NoNewWindow -RedirectStandardOutput "$t\w.txt"
  for ($i = 0; -not (Test-Connection 127.0.0.1 -TcpPort $script:port -Quiet); $i++) { if ($i -eq 100) { throw 'pas de Worker' }; Start-Sleep -Milliseconds 200 }
  $b = Start-Process "$p\banc.exe" "`"$p\Cloudex.exe`" `"$p\serveurs\essai`" $script:port $cas" -WorkingDirectory $p -PassThru -NoNewWindow -RedirectStandardOutput "$t\b.txt"; $null = $b.Handle
  if ($pendant) { & $pendant $b $p }
  if (-not $b.WaitForExit(600000)) { $b.Kill(); 'TROP LONG' }; $c = $b.ExitCode; Get-Content "$t\b.txt" -Encoding utf8 | ForEach-Object { Write-Host "  $_" }; if ($c -and -not $pendant) { $script:rates += $cas }
  Start-Sleep 1; Write-Host "  java restants : $(@(Get-Process java -ErrorAction SilentlyContinue).Count)"; Get-Process java -ErrorAction SilentlyContinue | Stop-Process -Force; $w | Stop-Process -Force; Start-Sleep 1 }
function Ranger($p, $m) { foreach ($d in 'serveurs', 'app\serveurs', 'app\cache') { Copier "$p\$d" "$m\$d" } }

$env:HEURES = '1'; $pc = "$t\pc"
Titre 'serveur au build 277, hébergé, puis son cache'; PC apres $pc $n; Banc $pc base; if ($script:rates) { throw 'base ratée' }; Ranger $pc "$t\modele"
if ($env:QUOI -ne 'gene') { Titre 'nouveau build préparé, appli au repos'; Banc $pc prepare; Ranger $pc "$t\pret" }

if ($env:QUOI -eq 'temps') {
  foreach ($i in 1..5) { $l = @(@('avant', 'modele'), @('apres', 'pret')); if ($i % 2 -eq 0) { [array]::Reverse($l) }; foreach ($x in $l) { Titre "$($x[0]) $i"; PC $x[0] $pc "$t\$($x[1])"; $env:NOM = "$($x[0]) $i"; Banc $pc heberge } }
  Titre 'lancement suivant'; $env:NOM = 'suivant'; Banc $pc heberge
}
if ($env:QUOI -eq 'cas') {
  $env:NOM = ''; Titre 'sorti il y a 1 h, pas préparé'; PC apres $pc "$t\modele"; Banc $pc heberge
  Titre 'sorti il y a 25 h, pas préparé'; $env:HEURES = '25'; PC apres $pc "$t\modele"; Banc $pc heberge; $env:HEURES = '1'
  foreach ($s in 'trou', 'bits', 'coupé') { Titre "cache préparé abîmé ($s)"; PC apres $pc "$t\pret"; $f = (Get-ChildItem "$pc\app\serveurs\essai\aot\prochain\aot\*.aot").FullName; $q = (Get-Item $f).LastWriteTimeUtc; $g = [IO.File]::Open($f, 'Open'); $z = [byte[]]::new(1MB)
    if ($s -eq 'trou') { $g.Position = [long]($g.Length / 3); $g.Write($z, 0, $z.Length) } elseif ($s -eq 'bits') { $a = [Random]::new(1); 1..200 | ForEach-Object { $g.Position = $a.Next(8192, $g.Length); $v = $g.ReadByte(); $g.Position--; $g.WriteByte($v -bxor 4) } } else { $g.SetLength([long]($g.Length / 2)) }
    $g.Dispose(); [IO.File]::SetLastWriteTimeUtc($f, $q); if ($s -eq 'bits') { Copy-Item $f "$t\abime.aot" }; Banc $pc heberge; Write-Host "  préparation encore là : $(Test-Path "$pc\app\serveurs\essai\aot\prochain")" }
  Titre 'retour en arrière : 278 en service, puis le 277 remis à la main'; PC apres $pc "$t\pret"; Banc $pc heberge; Copy-Item "$t\277.jar" "$pc\serveurs\essai\server.jar" -Force; [IO.File]::WriteAllText("$pc\serveurs\essai\plugins\NE-PAS-METTRE-A-JOUR.txt", ''); Banc $pc retour
  Titre 'mises à jour coupées alors qu''un build est prêt'; PC apres $pc "$t\pret"; [IO.File]::WriteAllText("$pc\serveurs\essai\plugins\NE-PAS-METTRE-A-JOUR.txt", ''); Banc $pc retour
  Titre 'héberger pendant la préparation'; PC apres $pc "$t\modele"; Banc $pc coupe
  Titre 'un jeu s''ouvre pendant la préparation'; PC apres $pc "$t\modele"; Banc $pc jeu
  Titre 'appli tuée pendant la préparation'; PC apres $pc "$t\modele"; Banc $pc prepare { param($b, $p) while (-not (Test-Path "$p\app\serveurs\essai\aot\prochain\aot\essai")) { Start-Sleep -Milliseconds 200 }; Start-Sleep 4; $b.Kill() }; Banc $pc prepare; Banc $pc heberge
  Titre 'essai-optimisation'; $d = "$t\essai"; New-Item -ItemType Directory $d | Out-Null; Copy-Item "$t\apres.exe" "$d\Cloudex.exe"
  & $csc /nologo /codepage:65001 /langversion:5 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "/out:$d\essai.exe" "$src\tests\essai-optimisation.cs" "$src\tests\essai-commun.cs"; if ($LASTEXITCODE) { throw 'essai' }
  & "$d\essai.exe" "$d\Cloudex.exe" | Select-String 'ECHEC|build|réussis' | ForEach-Object { Write-Host "  $($_.Line)" }; if ($LASTEXITCODE) { $script:rates += 'essai-optimisation' }
}
if ($env:QUOI -eq 'gene') {
  foreach ($i in 1..3) { Titre "un jeu que l'appli ne reconnaît pas, $i"; Write-Host "  seul                   $(& "$t\jeu.exe" 20)"
    PC apres $pc "$t\modele"; Banc $pc prepare { param($b, $p) while (-not (Test-Path "$p\app\serveurs\essai\aot\prochain\aot\essai")) { Start-Sleep -Milliseconds 200 }; for ($k = 0; -not $b.HasExited -and $k -lt 12; $k++) { $x = & "$t\jeu.exe" 10; if (-not $b.HasExited) { Write-Host "  pendant la préparation $x" } } } }
}
if ($script:rates) { throw "en échec : $($script:rates -join ', ')" }; 'Tout est bon'; exit 0

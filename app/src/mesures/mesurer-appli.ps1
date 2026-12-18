# Mesure ce que Cloudex consomme sur ce PC : l'appli (C#), ses processus WebView2 (pages, GPU…),
# et à part le serveur de jeu et le tunnel quand ce PC héberge. Ne change rien, ne lance aucun
# serveur. Fenêtre PowerShell ordinaire (Windows PowerShell 5.1 suffit).
#
#   app\src\mesures\mesurer-appli.ps1                 mesure l'appli ouverte pendant 60 s
#   app\src\mesures\mesurer-appli.ps1 -Lancer         l'ouvre si elle est fermée et chronomètre le démarrage
#   -Duree 120 -Pas 2   durée de la mesure et écart entre deux relevés (secondes)
#   -Racine D:\Cloudex  dossier de Cloudex.exe (par défaut celui de ces sources)
#   -Arguments '--apercu'  passés à l'exe avec -Lancer (--apercu : interface d'exemple, sans cloud)
#
# Résultat : tableau à l'écran et app\mesures\appli-<date>.json (hors dépôt) ; la mesure précédente
# du même dossier est rappelée entre parenthèses. Processeur en % d'UN cœur (100 % = un cœur plein).
# « E/S » compte disque et réseau ensemble (compteurs de Windows par processus).
# La même mesure de l'interface seule, hors Windows : mesurer-interface.mjs, à côté.
# Attention : PowerShell ne distingue pas les majuscules, $appli (le processus) n'est pas $Racine.
param([int]$Duree = 60, [int]$Pas = 2, [switch]$Lancer, [string]$Racine, [string]$Arguments = '')
$ErrorActionPreference = 'Stop'
if (-not $Racine) { $Racine = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$noms = @('Cloudex.exe', 'Serveurs de jeu.exe', 'Serveur Minecraft.exe')
$coeurs = [Environment]::ProcessorCount

function Arrondi($x, $n = 1) { [Math]::Round([double]$x, $n) }
function Mo($o) { Arrondi ($o / 1MB) }

# Tous les processus en une requête (compteurs cumulés : temps processeur en 100 ns, E/S en octets).
function Releve {
    $p = @{}
    foreach ($x in Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name, CommandLine, ExecutablePath, KernelModeTime, UserModeTime, ReadTransferCount, WriteTransferCount, OtherTransferCount, WorkingSetSize, PrivatePageCount, ThreadCount, HandleCount) {
        $p[[int]$x.ProcessId] = $x
    }
    # Mémoire privée réellement en RAM (« Working Set - Private »), par processus.
    $prive = @{}
    try { foreach ($x in Get-CimInstance Win32_PerfRawData_PerfProc_Process -Property IDProcess, WorkingSetPrivate) { $prive[[int]$x.IDProcess] = [double]$x.WorkingSetPrivate } } catch { }
    # Processeur graphique : moteur le plus chargé de chaque processus (comme le Gestionnaire des
    # tâches : par type de moteur, 3D, copie, vidéo…, puis le plus haut), et sa mémoire dédiée.
    $gpu = @{}; $vram = @{}
    try {
        $moteurs = @{}
        foreach ($x in Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Property Name, UtilizationPercentage) {
            if ($x.Name -match '^pid_(\d+)_.*engtype_(.+)$') { $k = $Matches[1] + '|' + $Matches[2]; $moteurs[$k] = [double]$moteurs[$k] + $x.UtilizationPercentage }
        }
        foreach ($k in $moteurs.Keys) { $id = [int]$k.Split('|')[0]; if ($moteurs[$k] -gt [double]$gpu[$id]) { $gpu[$id] = $moteurs[$k] } }
        foreach ($x in Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory -Property Name, DedicatedUsage) {
            if ($x.Name -match '^pid_(\d+)_') { $vram[[int]$Matches[1]] = [double]$vram[[int]$Matches[1]] + $x.DedicatedUsage }
        }
    } catch { }
    [pscustomobject]@{ Heure = [DateTime]::Now; Proc = $p; Prive = $prive; Gpu = $gpu; Vram = $vram }
}

function Appli($r) {
    @($r.Proc.Values | Where-Object { $noms -contains $_.Name -and $_.ExecutablePath -and $_.ExecutablePath.StartsWith($Racine, 'OrdinalIgnoreCase') })
}

# L'appli et tous ses descendants, chacun rangé dans une sorte.
function Arbre($r, $appli) {
    $enfants = @{}
    foreach ($x in $r.Proc.Values) { $pp = [int]$x.ParentProcessId; if (-not $enfants[$pp]) { $enfants[$pp] = New-Object System.Collections.ArrayList }; [void]$enfants[$pp].Add($x) }
    $res = @(); $file = New-Object System.Collections.Queue; $file.Enqueue($appli)
    while ($file.Count) {
        $x = $file.Dequeue(); $res += $x
        if ($enfants[[int]$x.ProcessId]) { foreach ($e in $enfants[[int]$x.ProcessId]) { if ($e.ProcessId -ne $x.ProcessId) { $file.Enqueue($e) } } }
    }
    $res
}
function Sorte($x, $appli) {
    if ($x.ProcessId -eq $appli.ProcessId) { return 'appli (C#)' }
    $n = $x.Name.ToLower()
    if ($n -eq 'msedgewebview2.exe') {
        if ($x.CommandLine -match '--type=([a-z-]+)') {
            $t = $Matches[1]
            if ($t -eq 'renderer') { return 'WebView2 : pages' }
            if ($t -eq 'gpu-process') { return 'WebView2 : GPU' }
            return 'WebView2 : autres'
        }
        return 'WebView2 : navigateur'
    }
    if ($n -match '^(java|javaw|palserver|sonsoftheforestds)') { return 'serveur de jeu' }
    if ($n -match '^(playit|rathole)') { return 'tunnel' }
    if ($n -match '^(conhost|cmd)\.exe$') { return 'console' }
    return 'autre : ' + $x.Name
}

# ------------------------------------------------------------------ trouver (ou lancer) l'appli
$r = Releve
$appli = Appli $r | Select-Object -First 1
$demarrage = $null
if (-not $appli) {
    if (-not $Lancer) { Write-Host "Cloudex n'est pas ouvert depuis $Racine. Ouvre-le, ou relance avec -Lancer."; exit 1 }
    $exe = Join-Path $Racine 'Cloudex.exe'
    Write-Host "Lancement de $exe $Arguments"
    $chrono = [Diagnostics.Stopwatch]::StartNew()
    $lancement = @{ FilePath = $exe; WorkingDirectory = $Racine; PassThru = $true }
    if ($Arguments) { $lancement.ArgumentList = $Arguments }
    $lance = Start-Process @lancement
    $fenetre = $null; $pages = $null; $calme = $null; $calmes = 0; $avant = $null; $tAvant = 0; $pic = 0
    while ($chrono.Elapsed.TotalSeconds -lt 90) {
        Start-Sleep -Milliseconds 500
        $lance.Refresh()
        if (-not $fenetre -and $lance.MainWindowHandle -ne 0) { $fenetre = $chrono.ElapsedMilliseconds }
        $r = Releve
        $appli = $r.Proc[[int]$lance.Id]
        if (-not $appli) { break }
        $tous = Arbre $r $appli
        if (-not $pages -and ($tous | Where-Object { $_.CommandLine -match '--type=renderer' })) { $pages = $chrono.ElapsedMilliseconds }
        # Temps processeur par pid : un processus fermé entre deux relevés ne fait pas croire au calme.
        $cpuPid = @{}; foreach ($x in $tous) { $cpuPid[[int]$x.ProcessId] = [double]($x.KernelModeTime + $x.UserModeTime) }
        $cpu = 0.0; foreach ($id in $cpuPid.Keys) { if ($avant -ne $null -and $avant.ContainsKey($id)) { $cpu += $cpuPid[$id] - $avant[$id] } }
        $ram = ($tous | ForEach-Object { $r.Prive[[int]$_.ProcessId] } | Measure-Object -Sum).Sum
        if ($ram -gt $pic) { $pic = $ram }
        # Calme : trois relevés de suite sous 3 % d'un cœur, une fois les pages là.
        $t = $chrono.Elapsed.TotalSeconds
        if ($avant -ne $null -and $pages) {
            $pct = $cpu / 1e7 / ($t - $tAvant) * 100
            if ($pct -lt 3) { if ($calmes -eq 0) { $debutCalme = $tAvant }; $calmes++ } else { $calmes = 0 }
            if ($calmes -ge 3) { $calme = [int](1000 * $debutCalme); break }
        }
        $avant = $cpuPid; $tAvant = $t
    }
    $demarrage = [ordered]@{ fenetreMs = $fenetre; pagesMs = $pages; calmeMs = $calme; picRamMo = (Mo $pic); processeurS = (Arrondi ((@($avant.Values) | Measure-Object -Sum).Sum / 1e7) 2) }   # cumulé depuis le lancement
    Write-Host ("Démarrage : fenêtre {0} ms, pages {1} ms, calme {2} ms, pic de mémoire {3} Mo, processeur {4} s" -f $fenetre, $pages, $calme, $demarrage.picRamMo, $demarrage.processeurS)
    $r = Releve
}
if (-not $appli) { Write-Host "Cloudex introuvable."; exit 1 }
Write-Host ("Mesure de {0} (pid {1}) pendant {2} s…" -f $appli.Name, $appli.ProcessId, $Duree)

# ------------------------------------------------------------------ relevés
$releves = New-Object System.Collections.ArrayList
[void]$releves.Add($r)
$fin = [DateTime]::Now.AddSeconds($Duree)
while ([DateTime]::Now -lt $fin) {
    Start-Sleep -Seconds $Pas
    [void]$releves.Add((Releve))
    if (-not $releves[-1].Proc[[int]$appli.ProcessId]) {
        Write-Host "L'appli s'est fermée pendant la mesure."
        $releves.RemoveAt($releves.Count - 1); break
    }
}

# Par sorte : moyenne et pic de chaque grandeur sur les intervalles. Un processus qui n'existait
# pas au relevé d'avant ne compte pas pour le processeur ni les E/S de cet intervalle.
$sortes = [ordered]@{}
for ($i = 1; $i -lt $releves.Count; $i++) {
    $a = $releves[$i - 1]; $b = $releves[$i]
    $dt = ($b.Heure - $a.Heure).TotalSeconds
    $tous = Arbre $b $b.Proc[[int]$appli.ProcessId]
    $tour = @{}
    foreach ($x in $tous) {
        $s = Sorte $x $appli
        if (-not $tour[$s]) { $tour[$s] = @{ cpu = 0.0; ram = 0.0; commit = 0.0; es = 0.0; gpu = 0.0; vram = 0.0; threads = 0; handles = 0; n = 0 } }
        $t = $tour[$s]; $id = [int]$x.ProcessId; $old = $a.Proc[$id]
        if ($old) {
            $t.cpu += (($x.KernelModeTime + $x.UserModeTime) - ($old.KernelModeTime + $old.UserModeTime)) / 1e7 / $dt * 100
            $t.es += (($x.ReadTransferCount + $x.WriteTransferCount + $x.OtherTransferCount) - ($old.ReadTransferCount + $old.WriteTransferCount + $old.OtherTransferCount))
        }
        $t.ram += [double]$b.Prive[$id]; $t.commit += [double]$x.PrivatePageCount
        $t.gpu += [double]$b.Gpu[$id]; $t.vram += [double]$b.Vram[$id]
        $t.threads += $x.ThreadCount; $t.handles += $x.HandleCount; $t.n++
    }
    foreach ($s in $tour.Keys) {
        if (-not $sortes.Contains($s)) { $sortes[$s] = New-Object System.Collections.ArrayList }
        [void]$sortes[$s].Add($tour[$s])
    }
}
$total = ($releves[-1].Heure - $releves[0].Heure).TotalSeconds
$resume = [ordered]@{}
foreach ($s in $sortes.Keys) {
    $l = $sortes[$s]
    $m = { param($k) ($l | ForEach-Object { $_[$k] } | Measure-Object -Average -Maximum) }
    $resume[$s] = [ordered]@{
        processus = ($l | ForEach-Object { $_.n } | Measure-Object -Maximum).Maximum
        processeurMoyen = Arrondi (& $m 'cpu').Average; processeurPic = Arrondi (& $m 'cpu').Maximum
        gpuMoyen = Arrondi (& $m 'gpu').Average
        ramMo = Mo (& $m 'ram').Average; ramPicMo = Mo (& $m 'ram').Maximum
        engageMo = Mo (& $m 'commit').Average; vramMo = Mo (& $m 'vram').Average
        esMo = Mo (($l | ForEach-Object { $_.es } | Measure-Object -Sum).Sum)
        threads = ($l | ForEach-Object { $_.threads } | Measure-Object -Maximum).Maximum
        handles = ($l | ForEach-Object { $_.handles } | Measure-Object -Maximum).Maximum
    }
}

# ------------------------------------------------------------------ disque et réseau
function Taille($chemin) {
    if (-not (Test-Path -LiteralPath $chemin)) { return $null }
    $i = Get-Item -LiteralPath $chemin
    if (-not $i.PSIsContainer) { return Mo $i.Length }
    Mo ((Get-ChildItem -LiteralPath $chemin -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum)
}
$disque = [ordered]@{}
foreach ($c in @('Cloudex.exe', 'app\bin', 'app\ui', 'app\webview2', 'app\cache', 'app\java', 'app\playit', 'serveurs', 'sauvegardes')) {
    $disque[$c] = Taille (Join-Path $Racine $c)
}
$connexions = $null
try { $connexions = @(Get-NetTCPConnection -OwningProcess $appli.ProcessId -State Established -ErrorAction SilentlyContinue).Count } catch { $connexions = 0 }
$webview = $null
try { $webview = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}' -ErrorAction Stop).pv } catch { }
$version = $null
# [string] : sinon ConvertTo-Json écrit aussi les propriétés que PowerShell ajoute à la ligne (98 Mo).
try { $version = [string](Get-Content -LiteralPath (Join-Path $Racine 'app\version-appli.txt') -ErrorAction Stop | Select-Object -First 1) } catch { }

$resultat = [ordered]@{
    date = [DateTime]::Now.ToString('s'); version = $version; webview2 = $webview; coeurs = $coeurs
    dureeS = [Math]::Round($total); demarrage = $demarrage; sortes = $resume; disqueMo = $disque; connexionsAppli = $connexions
    heberge = [bool]($resume.Contains('serveur de jeu'))
}

# ------------------------------------------------------------------ rapport
$dossier = Join-Path $Racine 'app\mesures'
New-Item -ItemType Directory -Force -Path $dossier | Out-Null
$precedent = Get-ChildItem -LiteralPath $dossier -Filter 'appli-*.json' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
$avant = $null
if ($precedent) { try { $avant = Get-Content -Raw -Encoding UTF8 -LiteralPath $precedent.FullName | ConvertFrom-Json } catch { } }
$fichier = Join-Path $dossier ('appli-' + [DateTime]::Now.ToString('yyyy-MM-ddTHH-mm-ss') + '.json')
[IO.File]::WriteAllText($fichier, ($resultat | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))

function Avant($s, $k) {
    if (-not $avant -or -not $avant.sortes -or -not $avant.sortes.$s) { return '' }
    $v = $avant.sortes.$s.$k
    if ($v -eq $null) { return '' }
    ' (' + $v + ')'
}
Write-Host ''
Write-Host ("== Cloudex {0}, WebView2 {1}, {2} cœurs, {3} s{4}" -f $version, $webview, $coeurs, $resultat.dureeS, $(if ($resultat.heberge) { ', ce PC héberge' } else { '' }))
$lignes = foreach ($s in $resume.Keys) {
    $v = $resume[$s]
    [pscustomobject]@{
        Sorte = $s; Proc = $v.processus
        'Processeur %' = ('{0} / pic {1}{2}' -f $v.processeurMoyen, $v.processeurPic, (Avant $s 'processeurMoyen'))
        'GPU %' = $v.gpuMoyen
        'RAM Mo' = ('{0}{1}' -f $v.ramMo, (Avant $s 'ramMo'))
        'Engagé Mo' = $v.engageMo; 'VRAM Mo' = $v.vramMo; 'E/S Mo' = $v.esMo; Threads = $v.threads; Handles = $v.handles
    }
}
$lignes | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
$cloudex = @($resume.Keys | Where-Object { $_ -eq 'appli (C#)' -or $_ -like 'WebView2*' -or $_ -eq 'console' })
$cpuCloudex = ($cloudex | ForEach-Object { $resume[$_].processeurMoyen } | Measure-Object -Sum).Sum
$ramCloudex = ($cloudex | ForEach-Object { $resume[$_].ramMo } | Measure-Object -Sum).Sum
Write-Host ("Cloudex sans le jeu : {0} % d'un cœur, {1} Mo de RAM privée" -f (Arrondi $cpuCloudex), (Arrondi $ramCloudex))
if ($resultat.heberge) { Write-Host ("Serveur de jeu : {0} % d'un cœur, {1} Mo" -f $resume['serveur de jeu'].processeurMoyen, $resume['serveur de jeu'].ramMo) }
Write-Host ('Disque (Mo) : ' + (($disque.Keys | Where-Object { $disque[$_] -ne $null } | ForEach-Object { $_ + ' ' + $disque[$_] }) -join ', '))
if ($connexions -ne $null) { Write-Host "Connexions ouvertes de l'appli : $connexions" }
Write-Host ''
Write-Host "Résultat : $fichier"
if ($precedent) { Write-Host ('Entre parenthèses : ' + $precedent.Name) }

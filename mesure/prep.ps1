# Machine jetable de GitHub seulement : compile Cloudex.exe et les outils, pose un certificat local pour « cloud.essai.test ».
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$racine = (Resolve-Path "$PSScriptRoot\..").Path; $t = "$env:RUNNER_TEMP\m"; New-Item -ItemType Directory -Force $t, "$racine\app\bin" | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$w = '1.0.4258.31'; Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$w/microsoft.web.webview2.$w.nupkg" -OutFile "$t\wv.zip" -UseBasicParsing
if ((Get-FileHash "$t\wv.zip").Hash -ne '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9') { throw 'webview2' }
[IO.Compression.ZipFile]::ExtractToDirectory("$t\wv.zip", "$t\wv")
Copy-Item "$t\wv\lib\net462\Microsoft.Web.WebView2.Core.dll", "$t\wv\lib\net462\Microsoft.Web.WebView2.WinForms.dll", "$t\wv\runtimes\win-x64\native\WebView2Loader.dll" "$racine\app\bin"
& "$racine\app\src\compiler.ps1" -Sortie "$t\Cloudex.exe"; if ($LASTEXITCODE) { throw 'compil' }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($n in Get-ChildItem "$PSScriptRoot\*.cs") { & $csc /nologo /codepage:65001 /optimize+ /platform:x64 /unsafe "/out:$t\$($n.BaseName).exe" /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.Management.dll $n.FullName; if ($LASTEXITCODE) { throw $n.Name } }
$mot = 'essai'; $s = ConvertTo-SecureString $mot -AsPlainText -Force
$c = New-SelfSignedCertificate -DnsName 'cloud.essai.test' -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddDays(1)
Export-PfxCertificate -Cert $c -FilePath "$t\c.pfx" -Password $s -CryptoAlgorithmOption AES256_SHA256 | Out-Null
Import-PfxCertificate -FilePath "$t\c.pfx" -CertStoreLocation Cert:\LocalMachine\Root -Password $s | Out-Null
Add-Content "$env:SystemRoot\System32\drivers\etc\hosts" "`r`n127.0.0.1 cloud.essai.test" -Encoding ASCII; Clear-DnsClientCache
"T=$t", "PFX=$t\c.pfx" | Out-File $env:GITHUB_ENV -Encoding utf8 -Append
$o = Get-CimInstance Win32_OperatingSystem; $p = Get-CimInstance Win32_Processor | Select-Object -First 1
Write-Host "$($o.Caption) $($o.Version) ; $($p.Name) ; $($p.NumberOfLogicalProcessors) fils ; .NET $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release)"
Get-MpComputerStatus -ErrorAction SilentlyContinue | Format-List AMServiceEnabled, RealTimeProtectionEnabled, AntivirusEnabled | Out-String | Write-Host
$pref = Get-MpPreference -ErrorAction SilentlyContinue; Write-Host "Defender exclusions : $($pref.ExclusionPath -join ',') ; temps réel coupé : $($pref.DisableRealtimeMonitoring)"

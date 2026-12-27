# Machine jetable de GitHub seulement : compile les versions à comparer, démarre une fausse box sur une autre machine (WSL) et en fait la passerelle.
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'machine jetable seulement' }
$t = "$env:RUNNER_TEMP\m"; New-Item -ItemType Directory -Force $t | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$w = '1.0.4258.31'; Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$w/microsoft.web.webview2.$w.nupkg" -OutFile "$t\wv.zip" -UseBasicParsing
if ((Get-FileHash "$t\wv.zip").Hash -ne '56f7f4b8bf9aee4b8efefbbdd4f67d5f74ebd1b100ed0806da71bf76af481aa9') { throw 'webview2' }
[IO.Compression.ZipFile]::ExtractToDirectory("$t\wv.zip", "$t\wv")
foreach ($v in $env:VERSIONS -split ' ') {
  $n, $sha = $v -split '='; git worktree add -q --detach "$t\$n" $sha; New-Item -ItemType Directory -Force "$t\$n\app\bin" | Out-Null
  Copy-Item "$t\wv\lib\net462\Microsoft.Web.WebView2.Core.dll", "$t\wv\lib\net462\Microsoft.Web.WebView2.WinForms.dll", "$t\wv\runtimes\win-x64\native\WebView2Loader.dll" "$t\$n\app\bin"
  $p = "$t\p-$n"; New-Item -ItemType Directory -Force "$p\bin" | Out-Null; Copy-Item "$t\$n\app\bin\*" "$p\bin"
  & "$t\$n\app\src\compiler.ps1" -Sortie "$t\$n.exe"; if ($LASTEXITCODE) { throw "compil $n" }; Copy-Item "$t\$n.exe" "$p\Cloudex.exe"
}
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 /platform:x64 "/out:$t\banc.exe" "$PSScriptRoot\banc.cs"; if ($LASTEXITCODE) { throw 'banc' }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'; & $csc /nologo /codepage:65001 /platform:x64 "/out:$t\parcours.exe" "$PSScriptRoot\parcours.cs"; if ($LASTEXITCODE) { throw 'parcours' }
& $csc /nologo /codepage:65001 /target:library "/out:$t\FauxNat.dll" "$PSScriptRoot\FauxNat.cs"; if ($LASTEXITCODE) { throw 'fauxnat' }
Get-Service SSDPSRV, upnphost | Format-Table Name, Status, StartType | Out-String | Write-Host

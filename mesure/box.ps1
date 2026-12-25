$ErrorActionPreference = 'Continue'; $ProgressPreference = 'SilentlyContinue'; [Console]::OutputEncoding = [Text.Encoding]::UTF8; $t = "$env:RUNNER_TEMP\m"; $env:WSL_UTF8 = 1
$c = Get-Date; wsl --version; wsl --install -d Ubuntu-24.04 --no-launch --web-download; "WSL posé en $([int]((Get-Date) - $c).TotalSeconds) s"
Copy-Item "$PSScriptRoot\box.py" "$t\box.py"
$ip = (wsl -d Ubuntu-24.04 -u root -- hostname -I).Trim().Split(' ')[0]; "box : $ip"
$src = (wsl -d Ubuntu-24.04 -u root -- wslpath ("$t\box.py" -replace '\\', '/')).Trim()
Start-Process wsl -ArgumentList "-d Ubuntu-24.04 -u root -- python3 $src $ip" -WindowStyle Hidden; Start-Sleep 4
curl.exe -s "http://${ip}:5000/etat"; ''
# Internet garde son chemin par deux routes plus précises ; la passerelle par défaut devient la fausse box.
$r = Get-NetRoute -DestinationPrefix 0.0.0.0/0 | Sort-Object RouteMetric | Select-Object -First 1
foreach ($p in '0.0.0.0/1', '128.0.0.0/1') { New-NetRoute -DestinationPrefix $p -NextHop $r.NextHop -InterfaceIndex $r.InterfaceIndex -RouteMetric 1 -PolicyStore ActiveStore | Out-Null }
$i = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.InterfaceAlias -like '*WSL*' } | Select-Object -First 1)
Set-NetIPInterface -InterfaceIndex $i.InterfaceIndex -AddressFamily IPv4 -InterfaceMetric 1
New-NetRoute -DestinationPrefix 0.0.0.0/0 -NextHop $ip -InterfaceIndex $i.InterfaceIndex -RouteMetric 0 -PolicyStore ActiveStore | Out-Null
New-NetRoute -DestinationPrefix 1.1.1.1/32 -NextHop $ip -InterfaceIndex $i.InterfaceIndex -RouteMetric 0 -PolicyStore ActiveStore | Out-Null
Set-Service SSDPSRV -StartupType Manual; Start-Service SSDPSRV; Get-Service SSDPSRV | Format-Table Name, Status, StartType | Out-String
Set-NetFirewallRule -DisplayGroup 'Network Discovery' -Enabled True -Profile Any
Get-NetConnectionProfile | Format-Table InterfaceAlias, NetworkCategory | Out-String
Get-NetConnectionProfile | Set-NetConnectionProfile -NetworkCategory Private
ipconfig | Select-String 'adapter|IPv4|Gateway' | Out-String
$b = "http://${ip}:5000"

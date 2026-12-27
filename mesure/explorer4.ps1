# L'objet UPnP de Windows : pourquoi ne lit-il pas la description de la fausse box ?
. $PSScriptRoot\box.ps1
$o = [IO.File]::ReadAllBytes("$env:windir\System32\hnetcfg.dll")
foreach ($e in [Text.Encoding]::ASCII, [Text.Encoding]::Unicode) { [regex]::Matches($e.GetString($o), '[\x20-\x7e]{6,}') | ForEach-Object Value | Where-Object { $_ -match 'upnp|urn:|ssdp|gateway|iphlp|GetBest|GetAdapters|Nla|\.dll$|Policies|SOFTWARE|Beacon|Network' } | Select-Object -Unique -First 120 }
"=== services"; Get-Service netman, SharedAccess, upnphost, SSDPSRV, iphlpsvc, FDResPub, nlasvc, netprofm | Format-Table Name, Status, StartType | Out-String
Get-CimInstance Win32_NetworkConnection -ErrorAction SilentlyContinue | Out-String
$nlm = [Activator]::CreateInstance([Type]::GetTypeFromCLSID('DCB00C01-570F-4A9B-8D69-199FDBA5723B')); foreach ($n in $nlm.GetNetworks(3)) { "$($n.GetName()) categorie $($n.GetCategory()) connexion $($n.GetConnectivity())"; if ($env:QUOI -match 'prive') { try { $n.SetCategory(1) } catch { "$_" } } }
if ($env:QUOI -match 'services') { foreach ($s in 'netman', 'SharedAccess', 'upnphost', 'FDResPub') { Set-Service $s -StartupType Manual; Start-Service $s } }
foreach ($i in 1, 2) { & $t\banc.exe $t\avant.exe $b windows-join "{'rssdp':0}" 1 - }
$src = @'
using System; using System.Diagnostics; using System.Linq; using System.Reflection; using System.Threading;
static class M { static void Main() { var f = new Thread(() => { object n = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.NATUPnP")); for (int i = 0; i < 40; i++) { object l = n.GetType().InvokeMember("StaticPortMappingCollection", BindingFlags.GetProperty, null, n, null); if (l != null) { Console.WriteLine("la"); return; } Thread.CurrentThread.Join(200); }
 Console.WriteLine("absente ; " + string.Join(" ", Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Select(m => m.ModuleName))); }); f.SetApartmentState(ApartmentState.STA); f.Start(); f.Join(); } }
'@
Set-Content "$t\m.cs" $src; & C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo "/out:$t\m.exe" "$t\m.cs"; & "$t\m.exe"
Get-Service netman, SharedAccess, upnphost, SSDPSRV, iphlpsvc | Format-Table Name, Status, StartType | Out-String
Get-WinEvent -ListLog '*NAT*', '*UPnP*', '*SSDP*', '*Hnet*', '*SharedAccess*' -ErrorAction SilentlyContinue | Format-Table LogName, IsEnabled, RecordCount | Out-String
exit 0

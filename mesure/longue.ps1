param($exe, $v)
$n = Start-Process node '-e', '"require(''http'').createServer((q,r)=>{const n=+q.url.slice(1);r.writeHead(409);r.end(JSON.stringify({manquants:Array.from({length:n},(_,i)=>String(i).padStart(64,''0''))}))}).listen(20009,''127.0.0.1'')"' -PassThru -WindowStyle Hidden
Start-Sleep 2
$a = [Reflection.Assembly]::LoadFrom($exe); $lire = $a.GetType('Cloudex.Nuage').GetMethod('Lire')
foreach ($k in 900, 980, 100000, 130000) {
    $q = [Net.WebRequest]::Create("http://127.0.0.1:20009/$k"); $c = [Diagnostics.Stopwatch]::StartNew()
    try { $x = $lire.Invoke($null, @($q, 268435456, 0)); "$v : $k manquants, code $($x.Code), $($x.Brut.Length) octets lus en $($c.ElapsedMilliseconds) ms" }
    catch { "$v : $k manquants, ÉCHEC : $($_.Exception.InnerException.Message)" }
}
Stop-Process $n

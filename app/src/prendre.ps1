# Prendre <url> <sha256> <fichier> : télécharge un fichier à une version fixe et refuse tout autre contenu.
# Chargé par publier-github.ps1 et compilateur.ps1 : . (Join-Path $ici 'prendre.ps1')
function Prendre([string]$url, [string]$sha, [string]$fichier) {
    for ($essai = 1; ; $essai++) {
        try { (New-Object Net.WebClient).DownloadFile($url, $fichier); break }
        catch { if ($essai -ge 4) { throw }; Start-Sleep -Seconds (3 * $essai) }
    }
    if ((Get-FileHash -LiteralPath $fichier -Algorithm SHA256).Hash -ne $sha) { throw "$url n'est pas le fichier attendu" }
}

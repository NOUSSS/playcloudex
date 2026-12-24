# Prépare une machine Windows neuve de GitHub pour essai-windows.mjs : deux copies de Cloudex (deux « PC »), WebView2,
# un faux dash.cloudflare.com sur cette machine et des navigateurs sans questions. Il change le fichier hosts, les
# certificats et les règles des navigateurs : refusé ailleurs que sur une machine jetable de GitHub.
#   powershell -File essai-windows.ps1 -Zip <Cloudex.zip> -Travail <dossier>
param([Parameter(Mandatory = $true)][string]$Zip, [Parameter(Mandatory = $true)][string]$Travail)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw "essai refusé : seulement sur une machine jetable de GitHub" }

# Deux dossiers : deux PC différents pour Cloudex.
foreach ($pc in 'pc1', 'pc2') { Expand-Archive -LiteralPath $Zip -DestinationPath (Join-Path $Travail $pc) }

# WebView2 : absent de la liste des logiciels de ces machines, alors qu'un Windows 11 l'a toujours.
$cle = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
$version = "HKLM:\SOFTWARE\WOW6432Node\$cle", "HKLM:\SOFTWARE\$cle", "HKCU:\Software\$cle" |
    ForEach-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).pv } | Where-Object { $_ -and $_ -ne '0.0.0.0' } | Select-Object -First 1
if (-not $version) {
    $installeur = Join-Path $Travail 'webview2.exe'
    Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $installeur -UseBasicParsing
    $signature = Get-AuthenticodeSignature $installeur
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "l'installeur de WebView2 n'est pas signé par Microsoft" }
    $p = Start-Process $installeur '/silent', '/install' -Wait -PassThru
    if ($p.ExitCode) { throw "WebView2 ne s'installe pas (code $($p.ExitCode))" }
    $version = 'installé'
}
Write-Host "WebView2 : $version"

# Par où essai-windows.mjs pilote la fenêtre de Cloudex. Tout tourne en administrateur sur ces machines, et WebView2 y
# ignore alors WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS : seule cette règle passe.
$port = 9333
$regle = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments'
New-Item $regle -Force | Out-Null
New-ItemProperty $regle -Name 'Cloudex.exe' -Value "--remote-debugging-port=$port" -Force | Out-Null

# La page de connexion de Cloudflare, jouée par essai-windows.mjs : son nom mène ici, avec un certificat d'ici.
$pfx = Join-Path $Travail 'connexion.pfx'
$mot = [Guid]::NewGuid().ToString('N')
$secret = ConvertTo-SecureString $mot -AsPlainText -Force
$certificat = New-SelfSignedCertificate -DnsName 'dash.cloudflare.com' -CertStoreLocation Cert:\LocalMachine\My -NotAfter (Get-Date).AddDays(1)
Export-PfxCertificate -Cert $certificat -FilePath $pfx -Password $secret -CryptoAlgorithmOption AES256_SHA256 | Out-Null
Import-PfxCertificate -FilePath $pfx -CertStoreLocation Cert:\LocalMachine\Root -Password $secret | Out-Null
Add-Content -LiteralPath "$env:SystemRoot\System32\drivers\etc\hosts" -Value "`r`n127.0.0.1 dash.cloudflare.com" -Encoding ASCII
Clear-DnsClientCache

# Ni accueil du premier lancement, ni DNS à eux ; un lien cloudex:// ouvre l'appli sans la question du navigateur
# (chez un joueur, elle se pose une fois).
foreach ($navigateur in 'Microsoft\Edge', 'Google\Chrome') {
    $regles = "HKLM:\SOFTWARE\Policies\$navigateur"
    New-Item $regles -Force | Out-Null
    New-ItemProperty $regles -Name DnsOverHttpsMode -Value 'off' -Force | Out-Null
    New-ItemProperty $regles -Name HideFirstRunExperience -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $regles -Name AutoLaunchProtocolsFromOrigins -Value '[{"protocol":"cloudex","allowed_origins":["*"]}]' -Force | Out-Null
}

# Cloudex ouvre ses pages dans le navigateur habituel. Ici, quel qu'il soit : l'Edge que pilote essai-windows.mjs, reconnu
# à son dossier de données. Sans --do-not-de-elevate, Edge se relance sans les droits d'administrateur, à côté de lui.
$edge = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe').'(default)'
$ouvrir = '"{0}" --user-data-dir="{1}" --do-not-de-elevate --single-argument %1' -f $edge, (Join-Path $Travail 'edge')
$applis = Get-Item 'HKLM:\SOFTWARE\RegisteredApplications'
$classes = @('https') + @($applis.GetValueNames() | ForEach-Object {
        (Get-ItemProperty ("HKLM:\" + $applis.GetValue($_) + '\URLAssociations') -ErrorAction SilentlyContinue).https
    }) | Where-Object { $_ } | Select-Object -Unique
foreach ($classe in $classes) {
    $commande = "HKLM:\SOFTWARE\Classes\$classe\shell\open\command"
    New-Item $commande -Force | Out-Null   # vidée aussi de DelegateExecute, qui passerait devant
    Set-Item $commande -Value $ouvrir
}
Write-Host "Navigateur : $($classes -join ', ')"

"PFX=$pfx", "PFX_MOT_DE_PASSE=$mot", "PORT_VUE=$port" | Out-File -FilePath $env:GITHUB_ENV -Encoding utf8 -Append
Write-Host 'Machine prête.'

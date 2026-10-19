# Dessine l'icône de l'appli (un bloc d'herbe en pixel art) dans icone.ico.
Add-Type -AssemblyName System.Drawing
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path

# Motif 16x16 : H = herbe, G = herbe foncée, T = terre, D = terre foncée, C = caillou
$motif = @(
    'HHGHHHHGHHHHHGHH',
    'HGHHHGHHHHGHHHHG',
    'HHHHHHHHGHHHHGHH',
    'GHHGHHHHHHHGHHHH',
    'HHHHGTHHHGHHHTHH',
    'THGTTTHGTTTHTTTG',
    'TTTTDTTTTTTTTDTT',
    'TDTTTTTCTTDTTTTT',
    'TTTTTTTTTTTTTTDT',
    'TTCTTDTTTTTTCTTT',
    'TTTTTTTTDTTTTTTT',
    'TDTTTTTTTTTTTTTT',
    'TTTTTCTTTTDTTCTT',
    'TTDTTTTTTTTTTTTT',
    'TTTTTTTDTTTCTTDT',
    'TCTTTTTTTTTTTTTT'
)
$couleurs = @{
    'H' = [Drawing.Color]::FromArgb(106, 170, 58)
    'G' = [Drawing.Color]::FromArgb(84, 140, 44)
    'T' = [Drawing.Color]::FromArgb(134, 96, 67)
    'D' = [Drawing.Color]::FromArgb(104, 73, 50)
    'C' = [Drawing.Color]::FromArgb(150, 150, 150)
}

$images = foreach ($taille in 16, 24, 32, 48, 64, 128, 256) {
    $bmp = New-Object Drawing.Bitmap $taille, $taille
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'NearestNeighbor'
    $pas = $taille / 16
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $pinceau = New-Object Drawing.SolidBrush $couleurs[[string]$motif[$y][$x]]
            $g.FillRectangle($pinceau, [float]($x * $pas), [float]($y * $pas), [float]$pas, [float]$pas)
            $pinceau.Dispose()
        }
    }
    $g.Dispose()
    $flux = New-Object IO.MemoryStream
    $bmp.Save($flux, [Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [pscustomobject]@{ Taille = $taille; Octets = $flux.ToArray() }
}

# Fichier .ico avec des images PNG (format accepté depuis Windows Vista)
$sortie = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $sortie
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$decalage = 6 + 16 * $images.Count
foreach ($i in $images) {
    $cote = if ($i.Taille -ge 256) { 0 } else { $i.Taille }
    $w.Write([byte]$cote); $w.Write([byte]$cote); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i.Octets.Length); $w.Write([uint32]$decalage)
    $decalage += $i.Octets.Length
}
foreach ($i in $images) { $w.Write($i.Octets) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $ici 'icone.ico'), $sortie.ToArray())

# Même image en PNG pour l'en-tête de l'interface
$ui = Join-Path $ici '..\ui'
New-Item -ItemType Directory -Force $ui | Out-Null
[IO.File]::WriteAllBytes((Join-Path $ui 'icone.png'), ($images | Where-Object Taille -eq 128).Octets)

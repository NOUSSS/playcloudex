# Dessine l'icône de Cloudex dans icone.ico : le porte-clés de l'appli, dont le trou est la
# lentille d'un Pokédex, avec un nuage imprimé dessus. Même dessin que le symbole #cloudex
# de app/ui/index.html (coordonnées du symbole #porte-cle, 14 × 22).
#   - 40 à 256 px : le dessin complet, penché de 12°, lentille cernée et reflet ;
#   - 20 à 32 px : droit, lentille et nuage plus gros, sans cerne ni reflet ;
#   - 16 px : dessiné case par case, sans nuage (en trois cases, il devient un pied).
# Le bloc d'herbe des serveurs Minecraft est à part : app/ui/minecraft.png.
Add-Type -AssemblyName System.Drawing
$ici = Split-Path -Parent $MyInvocation.MyCommand.Path

function Teinte([string]$hex) { [Drawing.Color]::FromArgb([Convert]::ToInt32($hex.Substring(1), 16) -bor 0xFF000000) }
$orange = Teinte '#f0682a'; $epaisseur = Teinte '#b8471a'; $blanc = Teinte '#f4f1ea'
$bleu = Teinte '#4a8af0'; $bleuFonce = Teinte '#2f6bd0'; $reflet = Teinte '#cfe2ff'; $encre = Teinte '#141210'

function Remplir($g, $couleur, $chemin) {
    $p = New-Object Drawing.SolidBrush $couleur
    $g.FillPath($p, $chemin); $p.Dispose(); $chemin.Dispose()
}
function Disque([float]$cx, [float]$cy, [float]$r) {
    $c = New-Object Drawing.Drawing2D.GraphicsPath
    $c.AddEllipse($cx - $r, $cy - $r, 2 * $r, 2 * $r); $c
}
# Le porte-clés : pointe en haut, coins du bas arrondis (rayon 2,25).
function PorteCle([float]$dx, [float]$dy) {
    $c = New-Object Drawing.Drawing2D.GraphicsPath
    $c.AddLine(7 + $dx, .75 + $dy, 13.25 + $dx, 5 + $dy)
    $c.AddLine(13.25 + $dx, 5 + $dy, 13.25 + $dx, 19 + $dy)
    $c.AddArc(8.75 + $dx, 16.75 + $dy, 4.5, 4.5, 0, 90)
    $c.AddLine(11 + $dx, 21.25 + $dy, 3 + $dx, 21.25 + $dy)
    $c.AddArc(.75 + $dx, 16.75 + $dy, 4.5, 4.5, 90, 90)
    $c.AddLine(.75 + $dx, 19 + $dy, .75 + $dx, 5 + $dy)
    $c.CloseFigure(); $c
}
# Le nuage : trois bosses posées sur une barre aux bouts ronds.
function Nuage($bosses, [float]$x, [float]$y, [float]$l, [float]$h) {
    $c = New-Object Drawing.Drawing2D.GraphicsPath
    $c.FillMode = 'Winding'
    foreach ($b in $bosses) { $c.AddEllipse($b[0] - $b[2], $b[1] - $b[2], 2 * $b[2], 2 * $b[2]) }
    $c.StartFigure()
    $c.AddArc($x, $y, $h, $h, 90, 180)
    $c.AddArc($x + $l - $h, $y, $h, $h, 270, 180)
    $c.CloseFigure(); $c
}
function Angle([float]$cx, [float]$cy, [float]$x, [float]$y) { [Math]::Atan2($y - $cy, $x - $cx) * 180 / [Math]::PI }

function Complet($g, [int]$taille) {
    # translate(128 128) rotate(-12) translate(-65.8 -103.4) scale(9.4), dans un carré de 256
    $g.ScaleTransform($taille / 256, $taille / 256)
    $g.TranslateTransform(128, 128); $g.RotateTransform(-12)
    $g.TranslateTransform(-65.8, -103.4); $g.ScaleTransform(9.4, 9.4)
    Remplir $g $epaisseur (PorteCle .5 .6)
    Remplir $g $orange (PorteCle 0 0)
    Remplir $g $encre (Disque 7 6.7 3.45)
    Remplir $g $blanc (Disque 7 6.7 2.9)
    Remplir $g $bleu (Disque 7 6.7 2.25)
    # Ombre de la lentille : le disque bleu moins un disque de 2,6 décalé vers le haut à gauche
    $c = New-Object Drawing.Drawing2D.GraphicsPath
    $a = Angle 7 6.7 9.1 5.9; $b = Angle 7 6.7 5.4 8.3
    $c.AddArc(4.75, 4.45, 4.5, 4.5, $a, $b - $a)
    $a2 = Angle 6.5 5.944 5.4 8.3; $b2 = Angle 6.5 5.944 9.1 5.9
    $c.AddArc(3.9, 3.344, 5.2, 5.2, $a2, $b2 - $a2)
    $c.CloseFigure()
    Remplir $g $bleuFonce $c
    Remplir $g $reflet (Disque 6.25 5.95 .72)
    Remplir $g $blanc (Nuage @(@(5, 15.7, 1.75), @(7.1, 14.6, 2.3), @(9.2, 15.7, 1.75)) 3.25 15.6 7.7 1.9)
}

function Petit($g, [int]$taille) {
    # translate(6.6 1.4) scale(1.32), dans un carré de 32
    $g.ScaleTransform($taille / 32, $taille / 32)
    $g.TranslateTransform(6.6, 1.4); $g.ScaleTransform(1.32, 1.32)
    Remplir $g $epaisseur (PorteCle .45 .55)
    Remplir $g $orange (PorteCle 0 0)
    Remplir $g $blanc (Disque 7 7 3.5)
    Remplir $g $bleu (Disque 7 7 2.5)
    Remplir $g $blanc (Nuage @(@(5.1, 16, 1.9), @(7.3, 14.8, 2.4), @(9.4, 16.1, 1.7)) 3.2 16 8 2.1)
}

# 16 px, une lettre par case : O orange, D épaisseur, W blanc, B bleu, N bleu foncé, H reflet.
$grille = @(
    '................',
    '.......OD.......',
    '......OOOD......',
    '.....OOOOOD.....',
    '....OOWWWWOD....',
    '...OOWHBBBWOD...',
    '...OOWBBBBWOD...',
    '...OOWBBBBWOD...',
    '...OOWBBNNWOD...',
    '...OOOWWWWOOD...',
    '...OOOOOOOOOD...',
    '...OOOOOOOOOD...',
    '...OOOOOOOOOD...',
    '...OOOOOOOOOD...',
    '....DDDDDDDDD...',
    '................'
)
$cases = @{ 'O' = $orange; 'D' = $epaisseur; 'W' = $blanc; 'B' = $bleu; 'N' = $bleuFonce; 'H' = $reflet }
function Cases($g) {
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $l = [string]$grille[$y][$x]
            if (-not $cases.ContainsKey($l)) { continue }
            $p = New-Object Drawing.SolidBrush $cases[$l]
            $g.FillRectangle($p, $x, $y, 1, 1); $p.Dispose()
        }
    }
}

# Image d'icône classique (DIB 32 bits, ligne du bas en premier, puis le masque 1 bit) : la
# classe Icon du .NET Framework, qui donne son icône à la fenêtre, lit mal les images PNG.
function Dib($bmp) {
    $t = $bmp.Width
    $zone = $bmp.LockBits((New-Object Drawing.Rectangle 0, 0, $t, $t), 'ReadOnly', ([Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $pixels = New-Object byte[] ($t * $t * 4)
    for ($y = 0; $y -lt $t; $y++) {
        [Runtime.InteropServices.Marshal]::Copy([IntPtr]($zone.Scan0.ToInt64() + $y * $zone.Stride), $pixels, $y * $t * 4, $t * 4)
    }
    $bmp.UnlockBits($zone)
    $ligneMasque = [int][Math]::Floor(($t + 31) / 32) * 4
    $f = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $f
    $w.Write([uint32]40); $w.Write([int32]$t); $w.Write([int32](2 * $t))
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]0)
    $w.Write([uint32]($t * $t * 4 + $ligneMasque * $t))
    $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($y = $t - 1; $y -ge 0; $y--) { $w.Write($pixels, $y * $t * 4, $t * 4) }
    for ($y = $t - 1; $y -ge 0; $y--) {
        $masque = New-Object byte[] $ligneMasque
        for ($x = 0; $x -lt $t; $x++) {
            if ($pixels[($y * $t + $x) * 4 + 3] -eq 0) { $masque[[int][Math]::Floor($x / 8)] = $masque[[int][Math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8)) }
        }
        $w.Write($masque)
    }
    $w.Flush(); ,$f.ToArray()   # la virgule : rendu en un seul tableau, pas octet par octet
}

# 20 et 40 px : tailles de Windows à 125 %.
$images = foreach ($taille in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
    $bmp = New-Object Drawing.Bitmap $taille, $taille, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.Clear([Drawing.Color]::Transparent)
    if ($taille -eq 16) { Cases $g }
    else {
        $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
        if ($taille -le 32) { Petit $g $taille } else { Complet $g $taille }
    }
    $g.Dispose()
    if ($taille -lt 256) { [byte[]]$octets = Dib $bmp }
    else {
        $flux = New-Object IO.MemoryStream
        $bmp.Save($flux, [Drawing.Imaging.ImageFormat]::Png)
        $octets = $flux.ToArray()
    }
    $bmp.Dispose()
    [pscustomobject]@{ Taille = $taille; Octets = $octets }
}

# Fichier .ico (le 256 px en PNG, format accepté depuis Windows Vista)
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

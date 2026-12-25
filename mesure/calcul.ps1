. $PSScriptRoot\commun.ps1
Titre 'calcul'; & $t\micro.exe $exe calcul; Titre 'json'; & $t\micro.exe $exe json; Titre 'pare-feu'; & $t\micro.exe $exe parefeu
Titre 'fichiers, Defender tel quel'; & $t\micro.exe $exe fichiers $d
Titre 'fichiers, Defender allumé'; Defender $true; & $t\micro.exe $exe fichiers $d
Titre 'fichiers, Defender allumé, dossier exclu'; Add-MpPreference -ExclusionPath $d; Start-Sleep 3; & $t\micro.exe $exe fichiers $d

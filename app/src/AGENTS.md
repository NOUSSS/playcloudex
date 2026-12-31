# Appli et Worker

- Une installation guidée (`Installation.cs`) met ses Workers à jour après l'appli, et l'appli d'un pote peut l'être avant
  eux : appli et Worker doivent marcher avec l'autre de la version d'avant.
- Les noms de ses Workers ne sont jamais ceux des `deployer*.ps1`, en service sur le même compte chez l'auteur du projet.
- Jamais d'écriture du monde sans le verrou, que tient le Worker.
- Adresses (`Direct.cs`) : ni relais ni tunnel en secours. Le port 25005 de Paper ne change pas, des hôtes l'ont enregistré dans
  leur jeu.
- `sauvegardes/` : une appli d'avant effacerait les `.dif`. Un monde ne quitte ce PC (`Place`) que si le cloud l'a entier.

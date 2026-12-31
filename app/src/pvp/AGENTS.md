# Serveur PVP (Paper 1.8.8, plugin maison)

- Chacun crée le sien : ni pseudo ni domaine de l'auteur ici, et rien d'une série connue dans le décor (dépôt public).
- `plugins/PVP/combats/` ne s'efface jamais : tous les ELO se refont depuis ce journal, ne rien recalculer à la main.
- Un constructeur de carte tourne hors du fil du jeu (`Travaux.java`) : il n'appelle ni le monde ni Bukkit, et ne change
  aucun champ statique.
- Le recul vient de `Recul.java` ; celui de `pandaspigot.yml` et `spigot.yml` ne sert qu'aux flèches.
- Rien ne vérifie qu'un décor ne gêne pas le jeu dans le lobby et les puits du Dropper : regarder soi-même.
- Escalier, étage, plafond ou meuble changé dans une map du Murder et du Prop Hunt : repasser `outils/Gabarit.java`.
- Une carte se juge au rythme d'un vrai joueur (une pause avant chaque saut) : un robot parfait qui passe ne prouve rien.
- `PVP.jar` fusionné sur main part chez tous les joueurs : l'y mettre (`construire.sh`) seulement quand l'auteur du projet a
  validé le jeu, jamais dans une PR qui ne change que les sources.
- Revenir en arrière : refaire le jar depuis les vieilles sources. L'ancien fichier serait ignoré, car la date la plus
  récente gagne, et un plugin d'avant efface des fiches les champs qu'il ne connaît pas.

# Serveur PVP (Paper 1.8.8, plugin maison)

- L'appli n'en sait rien : pour elle c'est un serveur Minecraft comme un autre. Le `server.jar` livré est
  PandaSpigot dont `Main-Class` devient `Lanceur` ; il retire `--nogui` et `plugins/Cloudex.jar`, que la
  1.8 refuse. Le plugin refait donc ce que l'appli attend de Cloudex.jar et de Paper (`Garde.java`,
  lignes de console de `Pvp.java`).
- Le monde est reconstruit à chaque démarrage et jamais écrit. Ce qui voyage : `plugins/PVP/`
  (`joueurs/`, et `combats/`, une ligne par combat, à ne jamais effacer : demandé par nouss).
  Une fiche écrite par un plugin d'avant, ou `Elo.REGLE` montée, fait refaire tous les ELO depuis ce journal
  au démarrage : ne rien recalculer à la main.
- ELO : seulement les combats de la file et leur revanche (choix de nouss), ni défis ni combats de groupe.
- Serveur cracké : n'importe qui peut prendre un pseudo. Pas d'`ops.json` livré ; on se met op par la
  console, le temps de régler `/recul`.
- Le recul est calculé par le plugin (`Recul.java`), pas par le serveur : ne pas toucher à celui de
  `pandaspigot.yml` ou `spigot.yml`, il ne sert qu'aux flèches. nouss le veut pareil à chaque coup : ne pas remettre ce qui le
  faisait varier en 1.8 (premier coup plus fort, clics de celui qui recule, adversaire en l'air).
- Décor : la DA est pirate. Rien ne doit gêner un combat : `Statue.bloc` refuse l'espace de jeu de la
  carte, et le décor posé autrement est à vérifier.
- Escalier, étage, plafond ou meuble changé dans une map du Murder et du Prop Hunt : repasser `outils/Gabarit.java`
  (plugin d'essai, usage en tête). Un escalier trop bas a enfermé un meurtrier dans les combles du manoir, et
  `Cachette.parcourir` ne le voit pas.
- Construire : `construire.sh` (variables dans son en-tête). Seul `PVP.jar` est dans le dépôt.
- Mettre en service, sans PC : copier le jar essayé dans `app/src/pvp/PVP.jar`. Sa fusion sur main le publie
  (`publier-pvp.yml`, `envoyer.mjs`), même pendant une partie : l'appli le pose au lancement suivant, scores
  intacts. Ne l'y mettre que quand nouss a validé le jeu, et ne pas toucher au jar dans une PR qui ne change que
  les sources. Un jar copié à la main dans `serveurs/pvp/plugins/` est donc remplacé au lancement : essayer
  sur un autre serveur. `serveurs.ps1 -PublierFichiers` sur `pvp` : redonner aussi `plugins\PVP.jar`, sinon l'appli
  le retire chez l'hôte. Revenir en arrière : remettre le jar d'avant, même chemin ;
  un plugin d'avant efface des fiches les champs qu'il ne connaît pas (l'ELO se refait, pas le reste).
- `server.jar` (si `Lanceur` change) et les réglages se posent encore depuis un PC, serveur éteint :
  `Cloudex.exe --serveur=pvp --synchro-seule` (sinon ce PC, en retard, reprendrait ceux du cloud), les remplacer dans
  `serveurs/pvp/`, puis la même commande.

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
  `pandaspigot.yml` ou `spigot.yml`, il ne sert pas.
- Décor : personnages, îles et emblèmes inventés pour ce serveur, à garder ainsi. Rien ne doit gêner un
  combat : `Statue.bloc` refuse l'espace de jeu de la carte, et le décor posé autrement est à vérifier.
- Construire : `construire.sh` (variables dans son en-tête). Les `.jar` ne sont pas dans le dépôt.
- Mettre en service : serveur éteint, remplacer `plugins/PVP.jar` (et `server.jar` si `Lanceur` change)
  dans `serveurs/pvp/`, puis `Cloudex.exe --serveur=pvp --synchro-seule`.

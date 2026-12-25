# Serveur PVP (Paper 1.8.8, plugin maison)

- Le même serveur pour tout le monde : chacun crée le sien depuis Cloudex, personne n'en change
  plugins, version ni réglages du jeu, sauf logo, description et places. Rien ici ne doit être propre à l'auteur du projet : ni pseudo, ni
  domaine. L'adresse affichée en jeu vient de l'appli (`CLOUDEX_ADRESSE`).
- `PVP.jar` contient aussi `reglages/` et `serveur.json` (le PandaSpigot à prendre). L'appli l'embarque et met chaque serveur
  d'accord avec lui avant de lancer (`app/src/Pvp.cs`). Elle fabrique le `server.jar` : PandaSpigot, dont `Main-Class` devient
  `Lanceur` ; il retire `--nogui` et `plugins/Cloudex.jar`, que la 1.8 refuse. Le plugin refait donc ce que l'appli attend de
  Cloudex.jar et de Paper (`Garde.java`, lignes de console de `Pvp.java`).
- « Done » vient dès que le lobby est prêt ; salles d'attente et arènes suivent sur d'autres fils, plusieurs à la fois
  (`Travaux.java`). Un constructeur de carte n'appelle donc ni le monde ni Bukkit, et ne change aucun champ statique que lit une autre carte.
- Le monde est reconstruit à chaque démarrage et jamais écrit. Ce qui voyage : `plugins/PVP/`
  (`joueurs/`, et `combats/`, une ligne par combat, à ne jamais effacer).
  Une fiche écrite par un plugin d'avant, ou `Elo.REGLE` montée, fait refaire tous les ELO depuis ce journal
  au démarrage : ne rien recalculer à la main.
- ELO : seulement les combats de la file et leur revanche, ni défis ni combats de groupe.
- Serveur cracké : n'importe qui peut prendre un pseudo. Pas d'`ops.json` livré ; on se met op par la
  console, le temps de régler `/recul`.
- Le recul est calculé par le plugin (`Recul.java`), pas par le serveur : ne pas toucher à celui de
  `pandaspigot.yml` ou `spigot.yml`, il ne sert qu'aux flèches. Il est pareil à chaque coup, exprès : ne pas remettre ce qui le
  faisait varier en 1.8 (premier coup plus fort, clics de celui qui recule, adversaire en l'air).
- Décor : la DA est pirate, créatures géantes originales, rien d'une série connue dans le dépôt. Un décor propre à un serveur
  se dépose dans `plugins/PVP/decors/<carte>.gz` (`Ajouts.java`). Rien ne doit gêner un combat : `Sculpture` et
  `Ajouts` refusent l'espace de jeu de la carte ; le lobby (parkour, panneaux) et les puits du Dropper ne sont pas gardés, à
  vérifier, comme le décor posé autrement.
- Escalier, étage, plafond ou meuble changé dans une map du Murder et du Prop Hunt : repasser `outils/Gabarit.java`
  (plugin d'essai, usage en tête). `Cachette.parcourir` ne voit pas un escalier trop bas.
- Une carte se juge au rythme d'un vrai joueur (une pause avant chaque saut) : un robot parfait qui passe ne prouve
  rien. Ce qui tue doit se voir.
- Construire : `construire.sh` (variables dans son en-tête). Seul `PVP.jar` est dans le dépôt.
- Mettre en service, chez tous : `construire.sh`, puis copier le jar essayé dans `app/src/pvp/PVP.jar`. Sa fusion sur main
  publie l'appli, qui le pose au lancement suivant, scores intacts ; pareil pour un réglage ou un PandaSpigot changé. Ne
  l'y mettre que quand l'auteur du projet a validé le jeu, et ne pas toucher au jar dans une PR qui ne change que les sources.
- Le jar le plus récent gagne, d'après la date que `construire.sh` écrit dans `plugin.yml`. Revenir en arrière : refaire le jar
  depuis les vieilles sources, jamais remettre l'ancien fichier (ignoré) ; un plugin d'avant efface des fiches les champs
  qu'il ne connaît pas (l'ELO se refait, pas le reste). Un jar fait à la main et posé dans `serveurs/<id>/plugins/` tient
  donc, jusqu'à la prochaine version publiée.

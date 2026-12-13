# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

Interface HTML d'une appli Windows (WebView2), une seule page (`app/ui/index.html`)
qui parle au C# par messages. Fenêtre de 1000 × 820 px à l'ouverture (mise à
l'échelle de Windows en plus), 560 × 560 au plus petit, souvent agrandie.

## Users

Une bande de potes francophones qui jouent ensemble (Minecraft Java et Bedrock,
Palworld, Sons of the Forest). Chacun a l'appli sur son PC, souvent ouverte à
côté du jeu. Ils viennent y voir si quelqu'un héberge, copier l'adresse, lancer
le serveur chez eux, passer la main en partant, regarder la page du serveur.

Un admin (Kenzo92) crée les serveurs, distribue les codes d'accès, règle les
adresses ; ses écrans (création, suppression, adresses) n'existent que pour lui.

## Product Purpose

Avoir un serveur « comme allumé tout le temps » sans payer d'hébergeur ni rien
configurer : le serveur tourne chez celui qui veut jouer, un PC à la fois, et le
monde le suit par le cloud. L'adresse ne change jamais, quel que soit le PC.

Réussite : un pote ouvre l'appli, comprend en un coup d'œil si on peut jouer et
où, et héberge ou rejoint sans poser de question.

## Positioning

L'hébergement à tour de rôle : un monde partagé qui passe de PC en PC (verrou,
passage de main, « Prendre la main »), une adresse fixe par tunnel, plusieurs
jeux sous le même principe. Des outils voisins existent (Zerocraft Sync,
embersave, SharedWorld) ; celui-ci reste privé, fait pour ce groupe.

## Operating Context

- Lancée sur Windows 10 et 11, mise à jour automatique, distribuée en zip.
- Un serveur = un code d'accès ; la liste à gauche montre les serveurs connus et
  qui les héberge.
- États d'un serveur Minecraft : arrêté, synchro, démarrage, en ligne chez moi
  ou chez un autre, passage de main, arrêt et envoi au cloud, erreurs (tunnel,
  cloud, plugins en retard). Console du serveur quand on héberge.
- Sons of the Forest : pas d'adresse ; l'hôte lance la partie dans le jeu,
  l'appli fait voyager la partie et les personnages ; la fermeture du jeu
  termine l'hébergement.
- Palworld : serveur dédié lancé par l'appli, adresse fixe, mot de passe du
  jeu ; pas de « Qui peut entrer ».
- Joueurs : pour Minecraft et Palworld, la page du serveur s'affiche dans
  l'appli (joueurs, classements, carte, progrès ; un clic sur un joueur ouvre
  sa fiche : inventaire, statistiques, progrès) ; onglet Joueurs dans l'appli
  pour Sons of the Forest seulement (personnage, inventaire, état de la partie,
  carte de l'île).
- Admin : création d'un serveur (Minecraft avec tous les réglages du monde, ou
  partie de Sons of the Forest), adresses playit à passer d'un serveur à
  l'autre, suppression.

## Capabilities and Constraints

- Une seule page HTML, sans framework ni étape de build ; polices chargées
  depuis Google Fonts (l'appli a besoin d'internet de toute façon).
- Le C# (C# 5, .NET Framework 4.8) envoie l'état complet à chaque changement
  (message `etat`) ; la page ne fait que l'afficher et renvoyer des actions.
- `--apercu` et ses variantes remplissent l'interface d'exemples sans rien
  lancer : c'est le banc de l'interface.
- D'autres jeux pourront s'ajouter : rien dans l'interface ne doit supposer
  qu'il n'y en a que trois.
- Tout le texte, le code et les journaux sont en français.

## Brand Commitments

- Nom : **Cloudex** (choisi le 4 novembre 2026), cloud + Pokédex. Il remplace « Serveurs de jeu » (versions 17 à
  29) et « Serveur Minecraft » (jusqu'à la 16).
- Logo : le porte-clés de l'appli, penché, dont le trou est la lentille d'un
  Pokédex, avec un nuage imprimé dessus (voir DESIGN.md, « Logo »).
- Une seule identité pour toute l'appli : le jeu d'un serveur se montre par
  son image, sa couleur d'accent et ses vues propres, jamais en repeignant
  l'appli.
- Tutoiement : l'appli parle aux potes comme un pote (« Entre le code que
  t'a donné l'admin »).
- L'inventaire Minecraft reste dessiné comme en jeu, sur le site (fiche d'un joueur).

## Evidence on Hand

- Vrais serveurs : Survie Lagon (`principal`), Créatif, Test, Sons of the Forest
  (`foret-essai`), Essai Sons of the Forest (`foret`).
- Données d'exemple réalistes par `"Cloudex.exe" --apercu`
  (`--apercu-vide`, `--apercu-joueurs`, `--apercu-sotf`, `--apercu --serveur=foret`).
  `--serveur=` seul, sans `--apercu`, lance la vraie appli.
- Icônes d'objets et skins réels de Minecraft dans `app/cache/` ; fond de carte
  et icônes de Sons of the Forest (SOTFEdit).
- Nom et logo posés en novembre 2026 ; pas d'autre image de marque.

## Product Principles

1. L'état d'abord : qui héberge, est-ce qu'on peut jouer, quelle adresse. Le
   reste attend.
2. Une action évidente à la fois : démarrer, rejoindre, passer la main, arrêter.
3. L'appli est un outil entre potes, pas un produit à vendre : directe,
   familière, jamais de ton marketing.
4. Le jeu se montre par ce qu'il est (ses objets, ses lieux, ses personnages),
   pas par un costume posé sur l'interface.
5. Rien ne se perd : chaque passage du monde est dit clairement, jusqu'à
   « Monde envoyé au cloud ».

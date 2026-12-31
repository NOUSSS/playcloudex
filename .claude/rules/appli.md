---
paths:
  - "app/src/*.cs"
  - "app/src/plugin/**"
  - "app/src/garde/**"
  - "app/src/coop/**"
---

# Appli (C#) et plugins Java

- C# 5 (csc du .NET Framework 4.8), ni NuGet ni projet. mcs, sous Linux, accepte plus que csc (`verif-csharp5.py`).
- Rien au lancement d'un serveur n'attend un téléchargement dont il peut se passer : un service muet empêcherait de jouer. La
  version déjà là sert.
- Essais : options dans l'en-tête de `Cloudex.cs`. Consommation : `app/src/mesures/`.
- Site affiché (`Fenetre.cs`), `Poster` n'envoie rien, à cause des codes et de la phrase du compte : passer par le canal.
- Rapport de plantage (`Plantage.cs`) : jamais la console du serveur, où tout le monde écrit.
- Sources de `plugin/` ou `garde/` changées : leur `construire.sh` refait `Cloudex.jar` ou `Garde.jar`, à commiter avec.
- Le code du serveur arrive au plugin par l'environnement de Java, jamais écrit dans le monde.
- Palworld, après une grosse mise à jour du jeu : refaire `banc-coop.mjs` avec une vraie partie (`PARTIE_COOP`).

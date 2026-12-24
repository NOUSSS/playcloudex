# Participer à Cloudex

Une correction, une idée, un texte mal tourné : une pull request suffit. Une fois acceptée, elle arrive chez tout le monde à la
mise à jour suivante. Pour un gros changement, [parles-en d'abord](https://github.com/NOUSSS/playcloudex/issues/new/choose).

Le code, les commentaires et les messages sont en français.

## Où sont les choses

| Dossier | Contenu |
| --- | --- |
| `app/src/` | l'appli Windows (C# 5, .NET Framework 4.8) |
| `app/src/worker/` | le Worker Cloudflare qui sait qui héberge et garde les mondes |
| `app/src/plugin/`, `app/src/garde/`, `app/src/pvp/` | les plugins Minecraft (Java) |
| `app/src/tests/` | les vérifications |
| `app/ui/` | l'interface locale de l'appli |
| `site/` | le site de chaque installation |

Les pièges et les choix déjà faits sont dans les `AGENTS.md`, un par dossier. L'allure de l'appli est dans
[DESIGN.md](../DESIGN.md), celle du site dans [site/DESIGN.md](../site/DESIGN.md).

## Essayer

L'interface, dans un navigateur, avec de faux serveurs (Node 22, sans Windows) :

```sh
node app/src/navigateur/servir.mjs 8137
```

L'appli, sous Windows, dans PowerShell 7. La première commande télécharge ce qu'il faut pour compiler et fabrique un `Cloudex.zip`
complet dans `essai` ; les fois suivantes, la seconde suffit :

```powershell
app\src\publier-github.ps1 -Sortie essai
app\src\compiler.ps1
```

`Cloudex.exe --apercu` montre l'interface remplie d'exemples, sans rien lancer.

## Vérifier

```sh
sh app/src/tests/verifier.sh
```

Il faut Node 22 et Python 3, ni réseau ni compte. La dernière ligne doit être « == Tout est bon ». GitHub refait ces vérifications
sur ta pull request, avec l'interface et le C# en plus.

## Proposer

```sh
git switch -c mon-idee
git commit -am "Ce que ça change"
gh pr create
```

`gh pr create` s'occupe d'envoyer ta branche. Dis ce que tu as essayé en vrai et ce que tu n'as pas pu essayer. Si l'interface
change, ajoute une capture sur ordinateur et une sur téléphone.

Ne mets jamais dans une pull request un code d'accès, un jeton, `app/connexion.txt` ou `reglages.json`.

Ton code est publié sous la licence du projet, la [GPL-3.0](../LICENSE).

---
paths:
  - "**/AGENTS.md"
  - "**/CLAUDE.md"
  - "**/DESIGN.md"
  - "PRODUCT.md"
  - ".claude/**/*.md"
---

# Écrire une consigne ou un commentaire

Un texte reste s'il empêche une erreur qu'un agent ferait en lisant le code :

- un piège : service externe, plateforme, ordre obligatoire, code qui semble mort ou faux mais ne l'est pas ;
- une protection des données, de la production ou de la sécurité, et ce qui exige l'accord de l'admin ;
- une commande ou une vérification introuvable dans le dépôt.

Le reste ne s'écrit pas : ce que le code, un nom, un test ou un script `verif-*` dit déjà, ce qu'un agent fait de
lui-même, un récit, une date, une PR, qui l'a demandé, un goût, un doublon, de l'insistance. Un interdit grave (secrets, monde,
publication) garde sa phrase même s'il est vérifié.

Forme : la contrainte, au présent, avec sa raison en une demi-phrase, 4 lignes au plus. Une règle change : réécrire le passage, ne pas
empiler.

Où :

- vérifiable : un script de `app/src/tests/`, lancé par `verifier.sh`, donc par la CI ;
- partout : `AGENTS.md` racine ;
- un dossier : son `AGENTS.md`, avec un `CLAUDE.md` voisin (`@AGENTS.md`) ;
- fichiers épars : une règle d'ici avec `paths:`, citée dans le tableau de la racine.

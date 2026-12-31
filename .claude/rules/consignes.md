---
paths:
  - "**/AGENTS.md"
  - "**/CLAUDE.md"
  - "**/DESIGN.md"
  - "PRODUCT.md"
  - ".claude/**/*.md"
---

# Écrire une consigne

Tout ce qui est chargé à chaque session coûte un peu d'attention sur chaque tâche. N'écrire que ce
que l'agent ne trouverait pas en lisant le code, ou mettrait du temps à retrouver :

- un piège (service externe, plateforme, code qui semble mort mais ne l'est pas) ;
- une décision qui n'est pas dans le dépôt (un choix, ce qui a été essayé et écarté, avec la
  raison en une demi-phrase) ;
- les commandes, et comment vérifier son travail ;
- ce qu'il ne faut jamais faire, et pourquoi.

Ne pas écrire :

- ce que fait le code, ni la liste de ses fichiers, champs, constantes ou délais : le code fait foi,
  un chemin suffit ;
- qui a demandé quoi ni quand, une citation, une ligne par remarque reçue : écrire la règle générale ;
- le récit d'un incident ou d'une PR : garder la règle qu'il a laissée, l'historique est dans git ;
- un « depuis le … » ajouté à la suite d'un passage : réécrire le passage quand la décision change ;
- la même règle dans deux fichiers : un seul l'écrit, l'autre y renvoie ;
- une règle qu'un banc ou un script vérifie déjà : au plus son nom en renvoi. Exception : un interdit
  grave (secrets, monde, publication) garde une phrase simple ;
- une suite d'étapes que l'agent trouverait seul, ou une consigne de ton générale ;
- de l'insistance (majuscules, gras, IMPORTANT).

Où la mettre : `AGENTS.md` racine pour ce qui vaut partout ; `AGENTS.md`
d'un dossier, avec un `CLAUDE.md` voisin qui ne contient que `@AGENTS.md`, pour ce qui ne vaut que
là (il se charge aussi pour ses sous-dossiers) ; une règle d'ici, avec `paths:`, pour des fichiers épars, citée dans le
tableau de la racine. Avant tout ça, si la règle peut se vérifier : un script de `app/src/tests/`, lancé par
`verifier.sh`, donc par la CI. `verif-consignes.mjs` vérifie la taille de ces fichiers, leur
`CLAUDE.md` voisin et que les chemins cités existent.

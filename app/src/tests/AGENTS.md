# Bancs et vérifications

Lancer un banc, ou un seul de ses cas (`CAS=<mot>`) : `LISEZ-MOI.txt`. Variables et groupes : en-tête de `verifier.sh`.

- Un test ne reste que s'il attrape une régression plausible que les bancs existants ne verraient pas ; « Tests
  gardés : aucun » est une réponse normale. Étendre un banc existant plutôt que créer un fichier. Pas de test qui recopie
  une constante ou guette un retrait.
- Un contrôle neuf a échoué une fois, le défaut remis exprès, et son message dit quoi faire.
- Une règle que l'ancien code viole garde une liste d'exceptions qui rétrécit, elle n'est pas coupée.
- « Santé de la CI » en échec sur une PR : c'est main qui est cassé ou redevenu lent, à réparer dans une PR à part.
- `essai-windows.mjs` clique dans la vraie appli : un texte ou un identifiant de l'accueil, de la création ou des boutons
  qui change se change aussi là, car aucune PR ne le lance.

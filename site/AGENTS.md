# Site (<site>)

- L'adresse d'un serveur ne s'affiche qu'avec son invitation, ou à un membre reconnu ou connecté (elle
  donne l'IP de l'hôte) : jamais dans `/public/` ni dans le HTML.
- `apercu.jpg` est la première vue de la landing (`index.html`) en 1200 × 630 : la refaire quand cette vue change.
- Une image d'une nouvelle source s'ajoute à la CSP de `worker.js`, pour cette page seule.
- Tester à 390 px de large, sans défilement horizontal.

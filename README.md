# Cloudex

Cloudex permet à un groupe de potes de partager des serveurs de jeu (Minecraft Java et Bedrock, Palworld) qui tournent
sur le PC de celui qui héberge, un seul à la fois. Le monde est rangé dans Cloudflare R2 et suit l'hôte, et l'adresse
du serveur ne change pas.

## Ce qu'il faut

- Windows 10 ou 11 (l'appli, ses scripts et la compilation).
- Un compte Cloudflare avec **un domaine** (les adresses de jeu sont `<serveur>.ton-domaine`). Il y aura bientôt une solution sans domaine.
- Le forfait payant des Workers (5 $ par mois) est conseillé : en gratuit, chaque appel n'a que 10 ms de calcul, et la
  carte du monde ou Palworld peuvent dépasser. Le stockage R2 est gratuit jusqu'à 10 Go.
- Pour l'hôte : une box qui accepte l'ouverture de ports (UPnP, ou une redirection faite à la main).

## Installer

1. **Le code.** Clone le dépôt (ou télécharge-le en zip) dans un dossier, par exemple `C:\dev\Cloudex`.
2. **Les réglages.** Copie `reglages.exemple.json` en `reglages.json` (ce fichier reste sur ton PC, git l'ignore) et
   remplis-le :
   - `compte` : l'identifiant de ton compte Cloudflare (tableau de bord, colonne de droite d'un domaine : Account ID) ;
   - `zone` : l'identifiant de ton domaine (Zone ID, au même endroit) ;
   - `domaine` : ton domaine, par exemple `exemple.fr` ;
   - `site` : l'adresse du site de Cloudex, par exemple `cloudex.exemple.fr` ;
   - `exemple` (facultatif) : un serveur montré en exemple sur la page d'accueil du site.
3. **Le stockage.** Dans Cloudflare, R2 : crée un seau nommé `survie-gifi`.
4. **Un jeton Cloudflare.** Crée un jeton d'API (Mon profil, Jetons d'API) avec les droits Workers Scripts, Workers R2
   Storage, API Tokens (pour le jeton DNS) et DNS sur ta zone. Il ne s'écrit nulle part : il se met dans la variable
   `CLOUDFLARE_API_TOKEN` le temps des commandes.
5. **La clé d'admin.** Crée `app\src\cle-admin.txt` avec une longue phrase au hasard (32 caractères ou plus). Elle
   permet de créer les serveurs et de publier l'appli ; ne la donne à personne.
6. **Le Worker** (il sait qui héberge, garde les mondes et tient le DNS) :
   ```powershell
   $env:CLOUDFLARE_API_TOKEN = '<jeton>'
   app\src\worker\deployer.ps1 -Secrets -JetonDns
   ```
   Il est en ligne à `https://survie-gifi.<ton-compte>.workers.dev`. Écris cette adresse dans `app\connexion.txt` :
   `url=https://survie-gifi.<ton-compte>.workers.dev`. Puis le MCP, pour que Claude, ChatGPT ou un autre agent IA
   lise tes mondes (Mon compte, dans l'appli) : `app\src\worker\deployer-mcp.ps1`.
7. **Les DLL WebView2.** Télécharge le paquet NuGet
   [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2) (c'est un zip), et copie dans
   `app\bin` : `lib\net462\Microsoft.Web.WebView2.Core.dll`, `lib\net462\Microsoft.Web.WebView2.WinForms.dll` et
   `runtimes\win-x64\native\WebView2Loader.dll`.
8. **L'appli.** `app\src\compiler.ps1` fait `Cloudex.exe`. Lance-le une fois, puis `app\src\compiler.ps1 -Publier`
   met cette version dans le cloud : les potes la recevront toute seule.
9. **Le site** (page de chaque serveur, Utilitaire, téléchargement de l'appli avec un code d'invitation) :
   ```powershell
   app\src\paquet.ps1
   site\deployer.ps1
   ```
   Le code d'invitation est tiré au sort et écrit dans `site\code-invitation.txt`.
10. **Le premier serveur.** Dans Cloudex, crée un serveur (bouton + de la liste). Donne son code d'accès à tes potes,
    avec le lien du site et le code d'invitation : ils téléchargent l'appli, tapent le code, et c'est tout.

Les notes d'admin (tâches courantes, sauvegardes, options) sont dans `app/src/LISEZ-MOI-admin.txt`.

## Publier par GitHub Actions

Le workflow « Publier l'appli » compile et publie l'appli à chaque fusion sur `main` qui la touche. Dans les réglages du
dépôt (Settings, Secrets and variables, Actions), pose le secret `CLOUDEX_CLE_ADMIN` (le contenu de
`app\src\cle-admin.txt`) et le secret `CLOUDEX_WORKER` (l'adresse du Worker ; un secret et pas une variable, que le journal afficherait).

### Essai complet sous Windows

Dépôt public seulement (sinon ces machines sont payantes, et l'essai se saute) : avant chaque publication, une machine
Windows de GitHub installe Cloudex, crée un serveur, l'héberge, envoie son monde, l'arrête et le reprend sur un deuxième
« PC » par le bouton « Héberger » du site, dans un navigateur. Il lui faut un compte Cloudflare qui ne sert qu'à ça, car il le vide :

1. un compte Cloudflare sans rien dedans, R2 activé une fois dans son tableau de bord ;
2. un jeton d'utilisateur (My Profile, API Tokens, Create Custom Token) limité à ce compte : Account > Workers Scripts : Edit,
   Workers R2 Storage : Edit, Account Settings : Read, Account Analytics : Read, et User > User Details : Read ;
3. ce jeton dans le secret `CLOUDFLARE_ESSAI_JETON` du dépôt.

Il ne doit rien coûter : l'essai refuse de partir au-delà de 40 % d'un quota gratuit (R2 et Workers), s'arrête à 60 %, et le
stockage s'efface tout seul au bout d'un jour si le ménage rate.

À la main : Actions, « Essai Windows », Run workflow. Les captures et les journaux sont dans les fichiers du lancement.
Pas couverts, à essayer sur un vrai PC : la box, les accords de Windows, l'adresse d'un serveur, un joueur qui entre.

## Vérifier sans Windows

`sh app/src/tests/verifier.sh` lance tous les bancs (Worker, site, liens, console…) dans Node, sans réseau ni secret.
Sa dernière ligne doit être « == Tout est bon ».

## Contenus d'autres projets

- `app/src/worker/ooz.wasm` : décompresseur Oodle tiré de [ooz-wasm](https://github.com/SnosMe/ooz-wasm) (GPL-3.0), aussi embarqué dans l'appli.
- Données de Palworld (`palworld-donnees.js`, `site/utilitaire-palworld*.json`) relevées sur paldb.cc, données de
  Minecraft relevées dans les fichiers du jeu. Minecraft, Palworld et Sons of the Forest sont des marques de leurs
  éditeurs (Mojang, Pocketpair, Endnight) ; Cloudex n'est lié à aucun d'eux.

## Licence

GPL-3.0 : voir `LICENSE`.

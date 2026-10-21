// Onglet « Joueurs » d'une partie de Sons of the Forest : le personnage de chaque joueur (vie,
// faim, soif, position, inventaire, armure, vêtements, objets fabriqués) et l'état de la partie
// (jours, saison, capture de la sauvegarde, carte de l'île, Kelvin et Virginia, avancement de
// l'histoire), lus dans les fichiers du serveur (voir Sotf.cs) :
// - personnages\<pseudo>.zip : le personnage de chaque joueur qui a hébergé la partie ;
// - monde\SaveData.zip : la partie, avec le personnage de son dernier hôte (partie.json → hote) ;
// - les personnages de ceux qui ont rejoint la partie sans l'héberger : le jeu ne les sauvegarde
//   que sur leur PC, leur appli les envoie au cloud à part (EnvoiPersonnages, route /personnages).
// D'un même joueur, le personnage le plus récent l'emporte. Comme pour Minecraft (FichesJoueurs),
// les fichiers sont lus dans le dossier du serveur quand ce PC héberge, sinon dans la dernière
// génération du cloud. Lecture seule : rien n'est modifié.
//
// Objets : ids d'après la liste de GameServerKings (tirée du jeu, build Steam 20228174 d'octobre
// 2025 : https://www.gameserverkings.com/knowledge-base/sons-of-the-forest/sons-of-the-forest-item-ids/)
// et SonsSdk/ItemIdentifiers.cs de RedLoader (https://github.com/ToniMacaroni/RedLoader) pour les
// plans qu'elle ne donne pas ; catégories, icônes et points d'armure d'après data/data.json de
// SOTFEdit (https://github.com/codengine/SOTFEdit, licence MIT). Aucune liste française n'est
// publiée : les noms sont traduits ici des noms anglais du jeu, ils peuvent différer de ceux de la
// version française. Les icônes (propriété d'Endnight Games, prises par SOTFEdit) sont
// téléchargées une fois chez GitHub dans app\cache\sotf\icones, servi sous https://cache.survie/.
// Saison, état et tenues des compagnons, emplacements d'armure et étapes de l'histoire : d'après le
// code de SOTFEdit (WeatherPageViewModel, FollowerPageViewModel, PlayerArmourSystemModel,
// data/data.json → namedIntKeys, lang/en.json).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SurvieGifi
{
    // ---------------------------------------------------------------- objets du jeu

    static class ObjetsSotf
    {
        class Objet
        {
            public string Nom, Categorie, Image;
            public int Armure;   // points d'une pièce d'armure neuve
        }

        // Ordre des catégories dans la page.
        public static readonly string[] Categories = { "armes", "outils", "vetements", "soins", "materiaux", "histoire" };

        // Icônes de SOTFEdit à une version figée du dépôt (celle-ci ne changera plus).
        const string Depot = "https://raw.githubusercontent.com/codengine/SOTFEdit/b74b6b7f5e0411d6451828dab0daf45cf38782f2/SOTFEdit/images/items/";

        // id|nom|catégorie|icône (sans .png)|points d'armure
        const string Liste = @"
78|Bûche|materiaux|Log
340|Guitare|armes|Guitar
341|Jumelles|outils|Binoculars
346|Rail de fusil à pompe|armes|ShotgunRail
351|Sac de fournitures|outils|
353|Taser|armes|StunGun
354|Lunettes de vision nocturne|outils|NightVisionGoggles
355|Pistolet|armes|CompactPistol
356|Hache moderne|armes|ModernAxe
358|Fusil à pompe|armes|ShotgunPumpAction
359|Machette|armes|Machete
360|Arc à poulies|armes|TacticalBow
361|Fusil|armes|Rifle
362|Munitions 9 mm|armes|Ammo
363|Cartouches à balle|armes|Ammo
364|Cartouches de chevrotine|armes|Ammo
365|Arbalète|armes|Crossbow
367|Katana|armes|Katana
368|Carreau d'arbalète|armes|CrossbowAmmoBolt
369|Munitions de taser|armes|Ammo
370|Boîte de munitions 9 mm|armes|Ammo
371|Boîte de cartouches de chevrotine|armes|Ammo
372|Boîte de cartouches à balle|armes|Ammo
373|Flèche en carbone|armes|TacticalBowAmmo
374|Silencieux|armes|PistolSuppressor
375|Viseur laser|armes|LaserSightMod
376|Rail de pistolet|armes|CompactPistolRail
378|Lampe pour arme|armes|FlashlightMod
379|Hache tactique|armes|TacticalAxe
380|Couteau|armes|CombatKnife
381|Grenade|armes|Grenade
382|Grenade|armes|Grenade
383|Rail de fusil|armes|RifleRailMod
386|Revolver|armes|Revolver
387|Munitions de fusil|armes|Ammo
388|Cocktail Molotov|armes|Molotov
389|Cocktail Molotov|armes|Molotov
390|Résine d'imprimante|materiaux|3DPrintedResin
391|Masque rouge|outils|Mask
392|Bâton|materiaux|Stick
393|Caillou|materiaux|Rock
394|Tronçonneuse|armes|TacticalChainsaw
395|Planche|materiaux|Log
396|Matraque électrique|armes|TaserStick
397|Shiitake|soins|ShitakeMushroom
398|Pleurote du panicaut|soins|KingOysterMushroom
399|Pied-de-mouton|soins|HydnumRepandumMushroom
400|Amanite tue-mouches|soins|FlyAmanitaMushroom
401|Œuf de tortue|soins|TurtleEgg
402|Sac à dos|outils|Backpack
403|Corde|materiaux|Rope
405|Os|materiaux|Bone
406|Quart de bûche|materiaux|Log
408|Demi-bûche|materiaux|Log
409|Trois quarts de bûche|materiaux|Log
410|Montre|materiaux|WristWatch
412|Traceur GPS|outils|GPSTracker
413|Briquet|outils|PlasmaLighter
414|Bouteille de vodka|materiaux|VodkaBottle
415|Tissu|materiaux|Cloth
416|Circuit imprimé|materiaux|CircuitBoard
417|Bombe collante|armes|TimeBomb
418|Fil électrique|materiaux|Wire
419|Ruban adhésif|materiaux|DuctTape
420|Pain de C4|armes|C4Brick
421|Nouilles ramen|soins|RamenNoodles
422|Outil de réparation|outils|RepairTool
423|Roman « Corporate Line »|histoire|Book
424|Roman « Puffton : bâtir un empire »|histoire|Book
425|Céréales Crunchie Wunchies|soins|CerealBox
426|Gourde imprimée|outils|3DPrintedFlask
428|Luge imprimée|outils|3DPrintedSled
430|Crâne|materiaux|Skull
431|Hache de pompier|armes|FireAxe
432|Ouvre-boîte|outils|CanOpener
433|Viande|soins|Meat
434|Conserve|soins|CannedFood
435|Masque doré|outils|Mask
436|Poisson|soins|Fish
437|Médicaments|soins|Pills
438|Ration militaire|soins|MREPack
439|Boisson énergisante|soins|EnergyDrink
440|Fusée éclairante|outils|Flare
441|Barre énergétique|soins|EnergyBar
443|Arc artisanal|armes|CraftedBow
444|Recycleur de plongée|outils|Rebreather
445|Myrtilles|soins|Blueberries
446|Baies jumelles|soins|Twinberries
447|Ronces remarquables|soins|Salmonberries
448|Symphorines|soins|Snowberries
449|Bois piquant|soins|DevilsClub
450|Prêle|soins|Horsetail
451|Aloe vera|soins|AloeVera
452|Achillée|soins|Yarrow
453|Épilobe|soins|Fireweed
454|Balsamorhize|soins|ArrowleafBalsamroot
455|Mélange de soin|soins|HealthMix
456|Mélange de soin +|soins|HealthMixPlus
457|Boîte de munitions de taser|armes|Ammo
459|Lance-pierre|armes|Slingshot
461|Mélange énergétique|soins|EnergyMix
462|Mélange énergétique +|soins|EnergyMixPlus
464|Nourriture pour chat|soins|CatFood
465|Chicorée|soins|Chicory
466|Huître|soins|Oyster
467|Pochette d'album|histoire|AlbumCover
468|Croix|armes|Cross
469|Bouteille d'air|outils|AirCanister
471|Lampe torche|outils|Flashlight
472|Peau de bête|materiaux|DeerHide
473|Armure de feuilles|vetements|LeafArmour|10
474|Lance artisanale|armes|CraftedSpear
476|Petit caillou|materiaux|SmallRock
477|Massue artisanale|armes|CraftedClub
479|Plume|materiaux|Feather
480|Bras|materiaux|SeveredArm
481|Jambe|materiaux|SeveredLeg
482|Tête|materiaux|SeveredHead
483|Kit d'urgence|soins|
484|Feuilles|materiaux|Leaf
485|Pelle|outils|Shovel
486|Talkie-walkie|outils|WalkieTalkie
487|Pyjama|vetements|Clothing
489|Pantalon tactique|vetements|Clothing
490|Sweat à capuche|vetements|Clothing
491|Blazer|vetements|Clothing
492|Smoking|vetements|Clothing
493|Veste en cuir|vetements|Clothing
494|Armure d'os|vetements|BoneArmour|35
495|Veste tactique|vetements|Clothing
496|Billets|materiaux|Money
499|Combinaison de plongée|vetements|Clothing
500|Doudoune|vetements|Clothing
501|Bottes|vetements|Clothing
502|Pièces|materiaux|Coins
503|Torche|outils|Torch
504|Bâche|materiaux|Tarp
506|Carapace de tortue|materiaux|TurtleShell
507|Flèche en pierre|armes|CraftedArrow
508|Bourse en peau|outils|LootPouch
509|Brochure Holosprings|histoire|BunkerPamphlet
517|Marmite|outils|CookingPot
518|Cible en papier|materiaux|PaperTarget
519|Armure en peau|vetements|DeerHideArmour|20
521|Note : éclairage de la grotte|histoire|Paper
522|Pistolet à corde|outils|RopeGun
523|Corde de tyrolienne|outils|ZiplineRope
524|Balle de golf|materiaux|GolfBall
525|Putter|armes|Putter
526|Note : testament de M. Puffton|histoire|Paper
527|Piles|outils|Batteries
528|Note : finances de M. Puffton|histoire|Paper
529|Balise GPS|outils|Sat
530|Plan : séchoir|histoire|Paper
531|Plan : chaise en bâtons|histoire|Paper
532|Plan : lit en bâtons|histoire|Paper
533|Plan : râtelier d'armes|histoire|Paper
534|Note : golf A|histoire|Paper
535|Note : golf B|histoire|Paper
536|Note : golf C|histoire|Paper
537|Note : golf D|histoire|Paper
538|Note : peinture A|histoire|Paper
539|Note : astrologie A|histoire|Paper
540|Note : astrologie B|histoire|Paper
541|Note : astrologie C|histoire|Paper
542|Note : politicien A|histoire|Paper
543|Note : politicien B|histoire|Paper
544|Note : politicien C|histoire|Paper
545|Note : ballet A|histoire|Paper
546|Note : chaussures qui grincent A|histoire|Paper
547|Note : chaussures qui grincent B|histoire|Paper
548|Note : chaussures qui grincent C|histoire|Paper
549|Plan : piège à os|histoire|Paper
550|Plan : piège tapette|histoire|Paper
551|Plan : piège à petits animaux|histoire|Paper
552|Livre de plans|histoire|Paper
553|Maille technique|materiaux|TechMesh
554|Armure technique|vetements|TechArmour|80
555|Survêtement|vetements|Clothing
556|Robe|vetements|Clothing
557|Combinaison en cuir|vetements|Clothing
558|Tenue de camouflage|vetements|Clothing
560|Grappin imprimé|outils|ZiplineHook
562|Avis de Holoville|histoire|HotelNotice
563|Avis de Holoville|histoire|HotelNotice
564|Avis de Holoville|histoire|HotelNotice
565|Avis de Holoville|histoire|HotelNotice
566|Carte d'accès maintenance|outils|KeycardA
567|Carte d'accès invité|outils|KeycardA
568|Carte d'accès VIP|outils|KeycardA
569|Bouchée de cervelle|soins|MeatBite
570|Bouchée de steak|soins|MeatBite
571|Bouchée de bacon|soins|MeatBite
572|Armure antique|vetements|GoldArmour
574|Roman « Rescued »|histoire|Book
575|Roman « Univers parallèles »|histoire|Book
576|Quart de planche|materiaux|Log
577|Demi-planche|materiaux|Log
578|Trois quarts de planche|materiaux|Log
579|Plan : chaise en os|histoire|Paper
580|Plan : échelle en bâtons|histoire|Paper
581|Plan : nichoir|histoire|Paper
582|Plan : piège à poissons|histoire|Paper
584|Plan : mannequin|histoire|Paper
585|Plan : épouvantail|histoire|Paper
586|Plan : jardinière murale|histoire|Paper
587|Plan : jardinière au sol|histoire|Paper
588|Plan : lustre en os|histoire|Paper
589|Guide de survie|histoire|Paper
590|Radio|outils|Radio
591|Plan : petite cabane en rondins|histoire|Paper
592|Peau de créature|materiaux|CreepyMeat
593|Armure de créature|vetements|CreepyArmour|40
594|Baies de guarana|soins|Guarana
595|Mûres|soins|Blackberries
596|Graines d'aloe vera|soins|Seeds
597|Graines de balsamorhize|soins|Seeds
598|Graines de mûre|soins|Seeds
599|Graines de myrtille|soins|Seeds
600|Graines de bois piquant|soins|Seeds
601|Graines d'épilobe|soins|Seeds
602|Graines de guarana|soins|Seeds
603|Graines de prêle|soins|Seeds
604|Graines de ronce remarquable|soins|Seeds
605|Graines de chicorée|soins|Seeds
606|Graines d'achillée|soins|Seeds
607|Plan : réserve de cailloux|histoire|Paper
608|Plan : réserve d'os|histoire|Paper
609|Plan : réserve de bûches|histoire|Paper
610|Plan : réserve de bâtons|histoire|Paper
611|Note : liste de chiffres|histoire|Paper
612|Note : coupure de journal|histoire|Paper
613|Note : coupure de journal (surenchère)|histoire|Paper
614|Note : gouvernement A|histoire|Paper
615|Note : gouvernement B|histoire|Paper
616|Note : gouvernement C|histoire|Paper
617|Note : cours de la Bourse|histoire|Paper
618|Flèche imprimée|armes|CraftedArrow
619|Maillot de bain|vetements|Clothing
620|Plan : table|histoire|Paper
621|Plan : étagère|histoire|Paper
622|Plan : chemin de pierres|histoire|Paper
623|Plan : étagère murale|histoire|Paper
624|Plan : torche murale|histoire|Paper
625|Plan : lampe-crâne suspendue|histoire|Paper
626|Planeur pliable|outils|
627|Carton de table de M. Puffton|histoire|Book
628|Carton de table de Mme Puffton|histoire|Book
629|Plan : récupérateur d'eau de pluie|histoire|Paper
630|Monocycle Knight V|outils|
631|Roman « Le Royaume d'au-delà »|histoire|Book
632|Plan : piège à ressort|histoire|Paper
633|Brochure de la secte|histoire|BunkerPamphlet
634|Panneau solaire|outils|SolarPanel
635|Ampoule|outils|Lightbulb
637|Caméra d'action|outils|ActionCam
638|Plan : luge en rondins|histoire|Paper
639|Combinaison spatiale|vetements|Clothing
640|Pierre|materiaux|stone-block
641|Plan : cheminée en pierre|histoire|Paper
642|Tête de canard|materiaux|duck
643|Tête d'aigle|materiaux|eagle-head
644|Tête de petite tortue|materiaux|turtle
645|Plan : support de trophée|histoire|Paper
646|Tête de lapin|materiaux|rabbit-head
647|Tête d'écureuil|materiaux|squirrel
648|Tête de mouette|materiaux|seagull
649|Plan : réserve de pierres|histoire|Paper
650|Tête de tortue|materiaux|turtle
651|Tête de cerf|materiaux|deer-head
652|Tête d'élan|materiaux|deer-head
653|Note personnelle A|histoire|Paper
654|Note personnelle B|histoire|Paper
655|Note personnelle C|histoire|Paper
656|Plan : piège à masse|histoire|Paper
657|Boîtier GPS imprimé|materiaux|Sat
658|Plan : piège à radio|histoire|Paper
659|Plan : radio|histoire|Paper
661|Batterie de voiturette de golf|outils|BatteryPackGolf
662|Fragment d'artefact A|histoire|ArtifactPieceA
663|Pioche|outils|PickAxe
664|Minerai de solafite|materiaux|Solafite
665|Plan : placage d'objets|histoire|Paper
666|Plan : croix électrique|histoire|Paper
667|Fragment d'artefact B|histoire|ArtifactPieceB
668|Fragment d'artefact C|histoire|ArtifactPieceC
669|Fragment d'artefact D|histoire|ArtifactPieceD
670|Plan : chaise macabre|histoire|Paper
671|Plan : canapé macabre|histoire|Paper
672|Plan : piège ultime|histoire|Paper
673|Plan : table ronde|histoire|Paper
674|Note : vieille note A|histoire|Paper
675|Note : vieille note B|histoire|Paper
676|Note : vieille note C|histoire|Paper
677|Note : e-mail de pêche A|histoire|Paper
678|Note : e-mail de pêche B|histoire|Paper
679|Plan : piège broyeur|histoire|Paper
680|Plan : projecteur|histoire|Paper
681|Plan : horloge|histoire|Paper
682|Plan : piège rotatif|histoire|Paper
683|Plan : lit double|histoire|Paper
684|Note : vieille note E|histoire|Paper
685|Note : vieille note D|histoire|Paper
686|Note : signe de la secte F|histoire|Paper
687|Note : e-mail de Puffton A|histoire|Paper
688|Plan : piège lance-épieux|histoire|Paper
689|Fragment d'artefact E|histoire|ArtifactPieceE
690|Notes|histoire|TactiTabNotes
691|Note : vieille note F|histoire|Paper
692|Note : e-mail de pêche C|histoire|Paper
693|Note : plan du bunker A|histoire|Paper
694|Note : e-mail de Jianyu A|histoire|Paper
695|Note : signe de la secte G|histoire|Paper
696|Note : signe de la secte H|histoire|Paper
697|Signe de la secte|histoire|Paper
698|Signe de la secte|histoire|Paper
699|Signe de la secte|histoire|Paper
700|Plan : râtelier à lances|histoire|Paper
701|Plan : lampe-jambe|histoire|Paper
702|Plan : réserve de bois de chauffage|histoire|Paper
703|Tenue de prêtre|vetements|Clothing
704|Plan : râtelier d'armes mural|histoire|Paper
705|Brochure du cirque|histoire|BunkerPamphlet
706|Note : coupure de journal D|histoire|Paper
707|Artefact|histoire|Artifact
708|Fragment d'artefact F|histoire|ArtifactPieceF
709|Plan : téléporteur|histoire|Paper
710|Plan : autel de répulsion|histoire|Paper
711|Plan : autel d'attraction|histoire|Paper
712|Fragment d'artefact G|histoire|ArtifactPieceG
713|Plan : comptoir de placage|histoire|Paper
714|Plan : placage d'armure en or|histoire|Paper
715|Tête de raton laveur|materiaux|raccoon-head
716|Note : page D|histoire|Paper
717|Note : vieille note G|histoire|Paper
718|Note personnelle E|histoire|Paper
719|Note personnelle F|histoire|Paper
720|Note personnelle G|histoire|Paper
721|Note : fragment A|histoire|Paper
722|Note : e-mail de Puffton B|histoire|Paper
723|Note : e-mail de Puffton C|histoire|Paper
724|Graines de baies jumelles|soins|Seeds
725|Graines de symphorine|soins|Seeds
726|Plan : lanceur de planeur|histoire|Paper
727|Armure de solafite|vetements|SolafiteArmour|130
728|Lapin vivant|materiaux|rabbit-head
729|Tête de mouffette|materiaux|skunk
749|Robe d'hôtesse de l'air|vetements|Clothing
";

        static Dictionary<int, Objet> table;
        static readonly object verrou = new object();

        static Dictionary<int, Objet> Table
        {
            get
            {
                lock (verrou)
                {
                    if (table != null) return table;
                    var t = new Dictionary<int, Objet>();
                    foreach (var ligne in Liste.Split('\n'))
                    {
                        var p = ligne.Trim().Split('|');
                        int id, armure = 0;
                        if (p.Length < 3 || !int.TryParse(p[0], out id)) continue;
                        if (p.Length > 4) int.TryParse(p[4], out armure);
                        t[id] = new Objet { Nom = p[1], Categorie = p[2], Image = p.Length > 3 && p[3].Length > 0 ? p[3] : null, Armure = armure };
                    }
                    return table = t;
                }
            }
        }

        static Objet Trouver(int id)
        {
            Objet o;
            return Table.TryGetValue(id, out o) ? o : new Objet { Nom = "Objet n° " + id, Categorie = "materiaux" };
        }

        // Pour la page : id, nom et catégorie (l'icône est ajoutée par Iconer).
        public static Dictionary<string, object> Decrire(int id)
        {
            var o = Trouver(id);
            return new Dictionary<string, object> { { "id", id }, { "nom", o.Nom }, { "cat", o.Categorie } };
        }

        public static string Nom(int id)
        {
            return Trouver(id).Nom;
        }

        public static int PointsArmure(int id)
        {
            return Trouver(id).Armure;
        }

        // Rang de la catégorie de l'objet dans la page (inconnue : à la fin).
        public static int Rang(int id)
        {
            int i = Array.IndexOf(Categories, Trouver(id).Categorie);
            return i < 0 ? Categories.Length : i;
        }

        // ------------------------------------------------ icônes

        static string Fichier(string image)
        {
            return Path.Combine(Chemins.Cache, @"sotf\icones", image + ".png");
        }

        static DateTime dernierEchec = DateTime.MinValue;

        // Donne son icône à chaque objet décrit (« icone », sous https://cache.survie/), après avoir
        // téléchargé celles qui manquent. GitHub injoignable : les objets restent sans icône, nouvel
        // essai dans 10 minutes. Une image que le dépôt n'a pas (404) est notée « .absent » : plus
        // redemandée.
        public static void Iconer(List<Dictionary<string, object>> objets, Action<string, long, long> progression)
        {
            var images = objets.Select(o => Trouver((int)o["id"]).Image)
                .Where(i => i != null && Regex.IsMatch(i, "^[A-Za-z0-9_-]+$")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var manquantes = images.Where(i => !File.Exists(Fichier(i)) && !File.Exists(Fichier(i) + ".absent")).ToList();
            if (manquantes.Count > 0 && (DateTime.Now - dernierEchec).TotalMinutes >= 10)
            {
                const string texte = "Téléchargement des icônes des objets…";
                progression(texte, 0, manquantes.Count);
                int faites = 0;
                bool echec = false;
                Nuage.EnParallele(manquantes, 6, image =>
                {
                    try { Telecharger(image); }
                    catch (WebException ex)
                    {
                        var rep = ex.Response as HttpWebResponse;
                        if (rep == null || rep.StatusCode != HttpStatusCode.NotFound) echec = true;
                        else
                        {
                            try { File.WriteAllBytes(Fichier(image) + ".absent", new byte[0]); }
                            catch { }
                        }
                    }
                    catch { echec = true; }
                    progression(texte, Interlocked.Increment(ref faites), manquantes.Count);
                });
                if (echec) dernierEchec = DateTime.Now;
            }
            foreach (var o in objets)
            {
                string image = Trouver((int)o["id"]).Image;
                o["icone"] = image != null && File.Exists(Fichier(image)) ? "sotf/icones/" + image + ".png" : null;
            }
        }

        static void Telecharger(string image)
        {
            // Seulement une image PNG : la page l'affiche telle quelle.
            TelechargementSotf.Fichier(Depot + image + ".png", Fichier(image), 1 << 20, 15000, TelechargementSotf.Png, "une image PNG");
        }
    }

    // Fichiers de SOTFEdit pris chez GitHub (icônes, carte) : lus en mémoire (au plus « limite »
    // octets), gardés seulement si « valide » les accepte, puis mis en place d'un coup (fichier
    // temporaire propre à chaque téléchargement). Une erreur HTTP sort en WebException.
    static class TelechargementSotf
    {
        public static void Fichier(string adresse, string destination, int limite, int delai, Func<byte[], bool> valide, string quoi)
        {
            var req = (HttpWebRequest)WebRequest.Create(adresse);
            req.UserAgent = "ServeurMinecraft-appli (survie-gifi)";
            req.Timeout = delai;
            req.ReadWriteTimeout = delai;
            byte[] octets;
            using (var rep = req.GetResponse())
            using (var flux = rep.GetResponseStream())
            using (var m = new MemoryStream())
            {
                var tampon = new byte[65536];
                int n;
                while ((n = flux.Read(tampon, 0, tampon.Length)) > 0)
                {
                    m.Write(tampon, 0, n);
                    if (m.Length > limite) throw new IOException("fichier trop gros : " + adresse);
                }
                octets = m.ToArray();
            }
            if (!valide(octets)) throw new IOException("pas " + quoi + " : " + adresse);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            string temporaire = destination + "." + Path.GetRandomFileName() + ".telechargement";
            File.WriteAllBytes(temporaire, octets);
            Nuage.Remplacer(temporaire, destination);
        }

        public static bool Png(byte[] o)
        {
            return o != null && o.Length >= 8 && o[0] == 0x89 && o[1] == (byte)'P' && o[2] == (byte)'N' && o[3] == (byte)'G';
        }

        public static bool Jpeg(byte[] o)
        {
            return o != null && o.Length >= 4 && o[0] == 0xFF && o[1] == 0xD8;
        }
    }

    // ---------------------------------------------------------------- carte de l'île

    // Fond de carte de SOTFEdit (images/map/dark.jpg, 4096 × 4096, 3,4 Mo, tiré des données de
    // https://github.com/lmachens/sons-of-the-forest-map), téléchargé une fois dans
    // app\cache\sotf\carte.jpg, en tâche de fond pour ne pas retenir l'onglet. Le passage des
    // coordonnées du jeu aux pixels est dans la page (CARTE_SOTF, repris de CoordinateConverter
    // de SOTFEdit).
    static class CarteSotf
    {
        const string Adresse = "https://raw.githubusercontent.com/codengine/SOTFEdit/b74b6b7f5e0411d6451828dab0daf45cf38782f2/SOTFEdit/images/map/dark.jpg";
        const string Url = "sotf/carte.jpg";
        static readonly object verrou = new object();
        static DateTime dernierEchec = DateTime.MinValue;
        static bool telechargement;

        // À la fin d'un téléchargement, réussi ou non (sur un fil de fond) : la fenêtre relit l'onglet.
        public static event Action Terminee;

        static string Fichier { get { return Path.Combine(Chemins.Cache, @"sotf\carte.jpg"); } }

        // Chemin de la carte sous https://cache.survie/ si elle est là. Sinon null, après avoir lancé
        // son téléchargement (un seul à la fois ; GitHub injoignable : nouvel essai dans 10 minutes) ;
        // enCours dit si un téléchargement tourne.
        public static string Preparer(out bool enCours)
        {
            enCours = false;
            if (File.Exists(Fichier)) return Url;
            lock (verrou)
            {
                if (!telechargement && (DateTime.Now - dernierEchec).TotalMinutes >= 10)
                {
                    telechargement = true;
                    ThreadPool.QueueUserWorkItem(_ => Telecharger());
                }
                enCours = telechargement;
            }
            return null;
        }

        static void Telecharger()
        {
            try { TelechargementSotf.Fichier(Adresse, Fichier, 16 << 20, 20000, TelechargementSotf.Jpeg, "une image JPEG"); }
            catch { lock (verrou) dernierEchec = DateTime.Now; }
            finally { lock (verrou) telechargement = false; }
            var fin = Terminee;
            if (fin != null)
            {
                try { fin(); }
                catch { }
            }
        }
    }

    // ---------------------------------------------------------------- fiches des joueurs

    static class FichesSotf
    {
        const string FichierMonde = "monde/SaveData.zip", FichierInfos = "partie.json", FichierCapture = "monde/" + Sotf.Miniature;

        // Les fichiers de la partie : dans le dossier du serveur sur ce PC (manifeste null), ou dans
        // une génération du cloud (gardés dans app\cache\joueurs\<id> d'après leur sha256).
        // « rejoints » : les personnages envoyés par ceux qui ont rejoint la partie (GET /personnages),
        // récupérés avec « code » (celui de ce serveur, même si on en affiche un autre entre-temps).
        public static Dictionary<string, object> Lire(ServeurLocal ici, Arbre arbre, Manifeste m, Action<string, long, long> progression,
            List<Dictionary<string, object>> rejoints, string code)
        {
            string racine = ici.Dossier;
            string cache = Path.Combine(Chemins.Cache, "joueurs", ici.Id);
            var utilises = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> chemins;
            Func<string, byte[]> lire;
            if (m == null)
            {
                chemins = new List<string>();
                foreach (var rel in new[] { FichierMonde, FichierInfos, FichierCapture })
                    if (File.Exists(Path.Combine(racine, rel.Replace('/', '\\')))) chemins.Add(rel);
                string personnages = Path.Combine(racine, "personnages");
                if (Directory.Exists(personnages))
                    chemins.AddRange(Directory.GetFiles(personnages, "*.zip").Select(f => "personnages/" + Path.GetFileName(f)));
                lire = rel =>
                {
                    try
                    {
                        using (var flux = new FileStream(Path.Combine(racine, rel.Replace('/', '\\')), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var mem = new MemoryStream())
                        {
                            flux.CopyTo(mem);
                            return mem.ToArray();
                        }
                    }
                    catch { return null; }
                };
            }
            else
            {
                chemins = m.Fichiers.Keys.ToList();
                lire = FichesJoueurs.LecteurCloud(m, arbre, cache, utilises);
            }
            progression("Lecture de la partie…", 0, 0);

            var resultat = new Dictionary<string, object> { { "jeu", "sotf" } };
            var fiches = new List<Dictionary<string, object>>();

            // Celui dont le personnage est dans le monde : le dernier à avoir hébergé.
            string hote = null;
            if (chemins.Contains(FichierInfos))
            {
                try { hote = Json.Texte(Json.Serialiseur.DeserializeObject(Encoding.UTF8.GetString(lire(FichierInfos))) as Dictionary<string, object>, "hote"); }
                catch { }
            }
            if (chemins.Contains(FichierMonde))
            {
                using (var zip = Ouvrir(lire(FichierMonde)))
                {
                    var donnees = Donnees(zip);
                    var partie = Partie(zip, donnees);
                    resultat["partie"] = partie;
                    if (!string.IsNullOrEmpty(hote))
                    {
                        try { fiches.Add(Fiche(hote, zip, donnees)); }
                        catch { }
                    }
                    // La capture est facultative : son absence ou un échec de téléchargement n'empêche
                    // pas de montrer le reste.
                    if (chemins.Contains(FichierCapture))
                    {
                        try
                        {
                            string capture = Capture(lire(FichierCapture), cache, ici.Id, utilises);
                            if (capture != null) partie["capture"] = capture;
                        }
                        catch { }
                    }
                }
            }
            // Le même joueur peut être à plusieurs endroits (l'hôte dans le monde et dans personnages,
            // celui qui a rejoint après avoir hébergé) : on garde son personnage le plus récent.
            Action<string, Func<byte[]>> ajouter = (pseudo, octets) =>
            {
                try
                {
                    Dictionary<string, object> fiche;
                    using (var zip = Ouvrir(octets())) fiche = Fiche(pseudo, zip, Donnees(zip));
                    var deja = fiches.FirstOrDefault(f => string.Equals((string)f["nom"], pseudo, StringComparison.OrdinalIgnoreCase));
                    if (deja != null && (long)fiche["derniere"] <= (long)deja["derniere"]) return;
                    if (deja != null) fiches.Remove(deja);
                    fiches.Add(fiche);
                }
                catch { }   // personnage illisible : on passe
            };
            foreach (var rel in chemins.Where(c => c.StartsWith("personnages/", StringComparison.OrdinalIgnoreCase)
                && c.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && c.Count(x => x == '/') == 1))
                ajouter(Path.GetFileNameWithoutExtension(rel.Substring(rel.IndexOf('/') + 1)), () => lire(rel));
            foreach (var r in rejoints ?? new List<Dictionary<string, object>>())
            {
                string pseudo = Json.Texte(r, "pseudo"), h = Json.Texte(r, "h");
                if (string.IsNullOrEmpty(pseudo) || h == null || !Regex.IsMatch(h, "^[0-9a-f]{64}$")) continue;
                utilises.Add(h);
                ajouter(pseudo, () =>
                {
                    string fichier = Path.Combine(cache, h);
                    if (!File.Exists(fichier)) Nuage.RecupererObjet(h, fichier, null, code);
                    return File.ReadAllBytes(fichier);
                });
            }
            foreach (var f in fiches) f["hote"] = string.Equals((string)f["nom"], hote, StringComparison.OrdinalIgnoreCase);
            resultat["joueurs"] = fiches;
            var objets = fiches.SelectMany(Objets).ToList();
            var p = Json.Dico(resultat, "partie");
            foreach (var cle in new[] { "kelvin", "virginia" })
                objets.AddRange(Val.Liste(Json.Dico(p, cle), "objets").OfType<Dictionary<string, object>>());
            ObjetsSotf.Iconer(objets, progression);
            if (p != null)
            {
                bool enCours;
                string carte = CarteSotf.Preparer(out enCours);
                if (carte != null) p["carte"] = carte;
                else if (enCours) p["carteEnCours"] = true;
            }
            if (m != null) FichesJoueurs.Menage(cache, utilises);
            return resultat;
        }

        // Tous les objets décrits dans une fiche (pour leurs icônes).
        static IEnumerable<Dictionary<string, object>> Objets(Dictionary<string, object> fiche)
        {
            foreach (var cle in new[] { "inventaire", "rapide", "mains", "armure", "vetements", "fabriques" })
                foreach (var o in Val.Liste(fiche, cle).OfType<Dictionary<string, object>>()) yield return o;
            var tenu = Json.Dico(fiche, "tenu");
            if (tenu != null) yield return tenu;
        }

        // La capture que le jeu prend à chaque sauvegarde, copiée dans app\cache\joueurs\<id> pour la
        // page (sous https://cache.survie/) sous le nom capture-<empreinte>.png : déjà là, rien à
        // écrire ; nouvelle, les anciennes s'en vont. Le ménage des fichiers du cloud la laisse
        // (utilises).
        static string Capture(byte[] octets, string cache, string id, HashSet<string> utilises)
        {
            if (!TelechargementSotf.Png(octets) || !Regex.IsMatch(id, "^[A-Za-z0-9_-]+$")) return null;
            string empreinte;
            using (var sha = SHA256.Create()) empreinte = BitConverter.ToString(sha.ComputeHash(octets), 0, 6).Replace("-", "").ToLowerInvariant();
            string nom = "capture-" + empreinte + ".png";
            utilises.Add(nom);
            try
            {
                string fichier = Path.Combine(cache, nom);
                if (!File.Exists(fichier))
                {
                    Directory.CreateDirectory(cache);
                    File.WriteAllBytes(fichier + ".ecriture", octets);
                    Nuage.Remplacer(fichier + ".ecriture", fichier);
                    foreach (var ancienne in Directory.GetFiles(cache, "capture*.png"))
                        if (!string.Equals(Path.GetFileName(ancienne), nom, StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(ancienne); }
                            catch { }
                        }
                }
                return "joueurs/" + id + "/" + nom;
            }
            catch { return null; }
        }

        static ZipArchive Ouvrir(byte[] octets)
        {
            if (octets == null) throw new FileNotFoundException("sauvegarde introuvable");
            return new ZipArchive(new MemoryStream(octets), ZipArchiveMode.Read);
        }

        static string Texte(ZipArchive zip, string nom)
        {
            var e = zip.GetEntry(nom);
            if (e == null) return null;
            using (var lecteur = new StreamReader(e.Open(), Encoding.UTF8)) return lecteur.ReadToEnd();
        }

        // Les fichiers du jeu : {"Version":…,"Data":{"<Nom>":"<du JSON, en texte>"}}. « Data » du fichier.
        static Dictionary<string, object> Data(string texte)
        {
            if (texte == null) return null;
            return Json.Dico(Json.Serialiseur.DeserializeObject(texte) as Dictionary<string, object>, "Data");
        }

        static Dictionary<string, object> Interne(Dictionary<string, object> data, string cle)
        {
            string interne = Json.Texte(data, cle);
            if (interne == null) return null;
            try { return Json.Serialiseur.DeserializeObject(interne) as Dictionary<string, object>; }
            catch { return null; }
        }

        static Dictionary<string, object> Interne(ZipArchive zip, string fichier, string cle)
        {
            return Interne(Data(Texte(zip, fichier)), cle);
        }

        // SaveData.json : le monde entier dans une partie (700 Ko), les objets tenus à deux mains seulement
        // dans un personnage.
        static Dictionary<string, object> Donnees(ZipArchive zip)
        {
            try { return Data(Texte(zip, "SaveData.json")); }
            catch { return null; }
        }

        static long Date(Dictionary<string, object> etat)
        {
            var d = Sotf.Date(Json.Texte(etat, "SaveTime"));
            return d == DateTimeOffset.MinValue ? 0 : d.ToUnixTimeMilliseconds();
        }

        static readonly Dictionary<string, string> Modes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Normal", "Normal" }, { "Hard", "Difficile" }, { "HardSurvival", "Survie difficile" },
            { "Peaceful", "Paisible" }, { "Creative", "Créatif" }, { "Custom", "Personnalisé" }
        };

        // WeatherSystem._currentSeason.
        static readonly string[] Saisons = { "printemps", "été", "automne", "hiver" };

        static readonly Dictionary<string, string> Crashs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "snow", "dans la neige" }
        };

        // Étapes de l'histoire, dans les NamedIntDatas de GameState : 1 quand c'est fait, 0 ou rien
        // avant (le jeu les écrit dès le début de la partie, à 0). Groupe, puis « nom|clé,clé… » : une
        // des clés suffit.
        static readonly string[][] Etapes =
        {
            new[] { "Équipe retrouvée", "Le soldat pendu|HangingTacticalFound,HangingTacticalGpsPickedUp",
                "Le soldat enterré|BuriedTacticalFound,BuriedTacticalGpsPickedUp", "Le soldat du radeau|RaftTacticalFound,RaftTacticalGpsPickeUp" },
            new[] { "Bunkers ouverts", "Maintenance A|BunkerA.EntranceHatch", "Maintenance B|BunkerB.EntranceHatch",
                "Maintenance C|BunkerC.EntranceHatch", "Divertissement|EntertainmentBunker.EntranceDoor",
                "Restaurant|BunkerFoodAndDining.EntranceHatch,BunkerFoodAndDining.EntranceDoor",
                "Résidentiel|BunkerResidential.EntranceDoor", "Luxe|LuxuryBunker.EntranceDoor" },
            new[] { "Fin de l'histoire", "Histoire terminée|Endgame.CoreGameCompleted", "Resté sur l'île|Endgame.StayedOnIsland" }
        };

        static List<object> Avancement(Dictionary<string, object> etat)
        {
            var valeurs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in Val.Liste(etat, "NamedIntDatas").OfType<Dictionary<string, object>>())
            {
                string cle = Json.Texte(d, "SaveObjectNameId");
                if (cle != null) valeurs[cle] = Val.Entier(d, "SaveValue");
            }
            var groupes = new List<object>();
            foreach (var g in Etapes)
            {
                var etapes = new List<object>();
                foreach (var e in g.Skip(1))
                {
                    var p = e.Split('|');
                    long v;
                    bool fait = p[1].Split(',').Any(c => valeurs.TryGetValue(c, out v) && v > 0);
                    etapes.Add(new Dictionary<string, object> { { "nom", p[0] }, { "fait", fait } });
                }
                groupes.Add(new Dictionary<string, object> { { "titre", g[0] }, { "etapes", etapes } });
            }
            return groupes;
        }

        // Tenues des compagnons (OutfitId ; -1 : celle du début).
        static readonly string[] TenuesKelvin = { "Veste tactique", "Smoking", "Pyjama", "Veste en cuir marron", "Sweat à capuche",
            "T-shirt bleu", "Blazer", "Veste en cuir noire", "Combinaison spatiale", "Tenue de prêtre", "Tenue d'hôtesse de l'air" };
        static readonly string[] TenuesVirginia = { "Maillot de bain", "Survêtement", "Combinaison en cuir", "Tenue de camouflage",
            "Robe", "Robe turquoise", "Robe rouge" };

        // Ordres donnés à Kelvin (RobbyOrderManager), traduits quand on les a déjà vus dans une partie.
        static readonly Dictionary<string, string> Ordres = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "TAKE_BREAK", "Fait une pause" }
        };

        // Kelvin ou Virginia : State 2 en vie, 6 mort ; vie, soif, énergie et peur sur 100 (Virginia
        // monte à 120 de vie) ; Sentiment envers les joueurs de -100 à 100 (InfluenceMemory, absent tant
        // qu'elle ne les a pas croisés) ; Affection (Virginia) sur 100.
        static Dictionary<string, object> Compagnon(Dictionary<string, object> a, Dictionary<string, object> monde,
            Dictionary<string, object> donnees, bool kelvin)
        {
            var stats = Json.Dico(a, "Stats");
            long uid = Val.Entier(a, "UniqueId", long.MinValue);
            double vie = Val.Reel(stats, "Health");
            var c = new Dictionary<string, object>
            {
                { "mort", Val.Entier(a, "State", 2) == 6 || vie <= 0 },
                { "vie", Math.Round(vie, 1) }, { "vieMax", Math.Max(kelvin ? 100 : 120, vie) },
                { "soif", Math.Round(Val.Reel(stats, "Hydration"), 1) }, { "energie", Math.Round(Val.Reel(stats, "Energy"), 1) },
                { "peur", Math.Round(Val.Reel(stats, "Fear"), 1) },
                { "objets", Val.Liste(a, "EquippedItems").Select(Id).Where(id => id >= 0).Select(id => (object)ObjetsSotf.Decrire(id)).ToList() }
            };
            // Affection : Virginia seulement ; absente quand elle vaut 0 (valeur nulle non écrite).
            if (!kelvin && stats != null) c["affection"] = Math.Round(Val.Reel(stats, "Affection"), 1);
            var pos = Position(Json.Dico(a, "Position"));
            if (pos != null) c["pos"] = pos;
            foreach (var mem in Val.Liste(monde, "InfluenceMemory").OfType<Dictionary<string, object>>())
            {
                if (uid == long.MinValue || Val.Entier(mem, "UniqueId", long.MinValue) != uid) continue;
                var joueur = Val.Liste(mem, "Influences").OfType<Dictionary<string, object>>().FirstOrDefault(i => Json.Texte(i, "TypeId") == "Player");
                if (joueur != null) c["sentiment"] = Math.Round(Val.Reel(joueur, "Sentiment"), 1);
            }
            // OutfitId absent : la tenue 0 (valeur nulle non écrite ; SOTFEdit fait de même).
            long tenue = Val.Entier(a, "OutfitId", 0);
            var tenues = kelvin ? TenuesKelvin : TenuesVirginia;
            if (tenue >= 0 && tenue < tenues.Length) c["tenue"] = tenues[tenue];
            if (kelvin)
            {
                var ordre = Json.Dico(Json.Dico(Interne(donnees, "RobbyOrderManager"), "OrdersDict"), uid.ToString(CultureInfo.InvariantCulture));
                string nom = Json.Texte(ordre, "OrderName"), traduit;
                // Ordre pas encore traduit : un libellé neutre, et son nom dans le jeu pour l'infobulle.
                if (!string.IsNullOrEmpty(nom))
                {
                    c["ordre"] = Ordres.TryGetValue(nom, out traduit) ? traduit : "Exécute un ordre";
                    c["ordreJeu"] = nom;
                }
            }
            return c;
        }

        // {x, y, z} du jeu → [x, y, z] arrondis (y : altitude), comme la position des joueurs.
        static object[] Position(Dictionary<string, object> p)
        {
            if (p == null || !p.ContainsKey("x") || !p.ContainsKey("z")) return null;
            return new object[] { Math.Floor(Val.Reel(p, "x")), Math.Floor(Val.Reel(p, "y")), Math.Floor(Val.Reel(p, "z")) };
        }

        // Constructions en rondins, bâches… (ConstructionsSaveData.json : Structures, une liste par
        // sorte) : la position de chacune, pour la carte.
        static List<object> Constructions(ZipArchive zip)
        {
            var liste = new List<object>();
            foreach (var sorte in Val.Liste(Interne(zip, "ConstructionsSaveData.json", "Constructions"), "Structures"))
                foreach (var s in Val.Liste(sorte).OfType<Dictionary<string, object>>())
                {
                    var pos = Position(Json.Dico(s, "Position"));
                    if (pos != null) liste.Add(pos);
                }
            return liste;
        }

        // La partie : nom, mode, jours, heure du jeu, saison, Kelvin, Virginia et avancement.
        static Dictionary<string, object> Partie(ZipArchive zip, Dictionary<string, object> donnees)
        {
            var etat = Interne(zip, "GameStateSaveData.json", "GameState") ?? new Dictionary<string, object>();
            string nom = Json.Texte(etat, "GameName");
            // Jours de survie : GameDays (absent le premier jour), sinon le nom donné par le jeu
            // (« Normal 3 Days 15:01:02 »).
            long jours = Val.Entier(etat, "GameDays", -1);
            if (jours < 0)
            {
                var j = nom == null ? Match.Empty : Regex.Match(nom, @"(\d+) Days?\b");
                jours = j.Success ? long.Parse(j.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            }
            string mode = Json.Texte(etat, "GameType"), traduit;
            var partie = new Dictionary<string, object>
            {
                { "nom", nom }, { "mode", mode != null && Modes.TryGetValue(mode, out traduit) ? traduit : mode },
                { "jours", jours }, { "heure", Val.Entier(etat, "GameHours") }, { "minute", Val.Entier(etat, "GameMinutes") },
                { "date", Date(etat) }, { "avancement", Avancement(etat) }
            };
            // Le jeu n'écrit pas les valeurs nulles : pas de _currentSeason, c'est le printemps (0).
            var meteo = Interne(zip, "WeatherSystemSaveData.json", "WeatherSystem");
            long saison = meteo == null ? -1 : Val.Entier(meteo, "_currentSeason", 0);
            if (saison >= 0 && saison < Saisons.Length) partie["saison"] = Saisons[saison];
            string crash = Json.Texte(etat, "CrashSite"), lieu;
            if (crash != null && Crashs.TryGetValue(crash, out lieu)) partie["crash"] = lieu;
            try { partie["constructions"] = Constructions(zip); }
            catch { }
            // Kelvin (type 9) et Virginia (type 10) parmi les créatures du monde (le premier en vie s'il
            // y en a plusieurs).
            var monde = Interne(donnees, "VailWorldSim");
            if (monde != null)
            {
                foreach (var a in Val.Liste(monde, "Actors").OfType<Dictionary<string, object>>())
                {
                    long type = Val.Entier(a, "TypeId");
                    if (type != 9 && type != 10) continue;
                    string cle = type == 9 ? "kelvin" : "virginia";
                    var deja = Json.Dico(partie, cle);
                    if (deja != null && !(bool)deja["mort"]) continue;
                    partie[cle] = Compagnon(a, monde, donnees, type == 9);
                }
                long arbres = Val.Entier(Json.Dico(monde, "PlayerStats"), "CutTrees");
                if (arbres > 0) partie["arbres"] = arbres;
            }
            return partie;
        }

        // Valeurs de PlayerState : [{ Name, FloatValue | IntValue | BoolValue | FloatArrayValue … }]
        // (une valeur nulle n'est pas écrite).
        static Dictionary<string, Dictionary<string, object>> Reglages(Dictionary<string, object> etat)
        {
            var r = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Val.Liste(etat, "_entries").OfType<Dictionary<string, object>>())
            {
                string nom = Json.Texte(e, "Name");
                if (nom != null) r[nom] = e;
            }
            return r;
        }

        static double Reel(Dictionary<string, Dictionary<string, object>> r, string nom, double defaut = 0)
        {
            Dictionary<string, object> e;
            if (!r.TryGetValue(nom, out e)) return defaut;
            return Val.Reel(e, "FloatValue", Val.Reel(e, "IntValue", 0));
        }

        static int Id(object o)
        {
            var d = o as Dictionary<string, object>;
            return (int)(d != null ? Val.Entier(d, "ItemId", -1) : (long)Val.Reel(o, -1));
        }

        static Dictionary<string, object> Fiche(string pseudo, ZipArchive zip, Dictionary<string, object> donnees)
        {
            var etat = Interne(zip, "GameStateSaveData.json", "GameState");
            var inventaire = Interne(zip, "PlayerInventorySaveData.json", "PlayerInventory");
            var joueur = Interne(zip, "PlayerStateSaveData.json", "PlayerState");
            if (inventaire == null && joueur == null) throw new InvalidDataException("pas de personnage dans la sauvegarde");
            var r = Reglages(joueur);

            // Inventaire : un bloc par sorte d'objet, avec le nombre.
            var nombres = new Dictionary<int, long>();
            foreach (var b in Val.Liste(Json.Dico(inventaire, "ItemInstanceManagerData"), "ItemBlocks").OfType<Dictionary<string, object>>())
            {
                int id = (int)Val.Entier(b, "ItemId", -1);
                long n = Val.Entier(b, "TotalCount");
                if (id < 0 || n <= 0) continue;
                long avant;
                nombres.TryGetValue(id, out avant);
                nombres[id] = avant + n;
            }
            var liste = new List<object>();
            foreach (var kv in nombres.OrderBy(kv => ObjetsSotf.Rang(kv.Key))
                .ThenBy(kv => ObjetsSotf.Nom(kv.Key), StringComparer.Create(new CultureInfo("fr-FR"), true)))
            {
                var o = ObjetsSotf.Decrire(kv.Key);
                o["n"] = kv.Value;
                liste.Add(o);
            }
            // Accès rapide (la roue des objets) : cases dans l'ordre, null si vide.
            var rapide = new List<object>();
            foreach (var c in Val.Liste(Json.Dico(inventaire, "QuickSelect"), "Slots"))
            {
                int id = Id(c);
                rapide.Add(id < 0 ? null : ObjetsSotf.Decrire(id));
            }
            var mains = Val.Liste(inventaire, "EquippedItems").Select(Id).Where(id => id >= 0).Select(id => (object)ObjetsSotf.Decrire(id)).ToList();
            // Objet tenu à deux mains (bûche, pierre…), rangé à part dans SaveData.json.
            var tenus = Interne(donnees, "HeldOnlyItems");
            int tenu = (int)Val.Entier(tenus, "ItemId", -1);

            var armure = new List<object>();
            foreach (var p in Val.Liste(Interne(zip, "PlayerArmourSystemSaveData.json", "PlayerArmourSystem"), "ArmourPieces")
                .OfType<Dictionary<string, object>>().OrderBy(p => Val.Entier(p, "Slot")))
            {
                int id = (int)Val.Entier(p, "ItemId", -1);
                if (id < 0) continue;
                var o = ObjetsSotf.Decrire(id);
                o["points"] = Val.Reel(p, "RemainingArmourpoints");
                o["max"] = ObjetsSotf.PointsArmure(id);
                o["slot"] = Val.Entier(p, "Slot");
                armure.Add(o);
            }

            // Objets fabriqués : « crafted.<id sur 8 chiffres> » = combien de fois. Le kit d'urgence du
            // début y note ce qu'il contient (hache, GPS, briquet, guide) : pas des fabrications.
            var kit = new HashSet<int> { 379, 412, 413, 589 };
            var fabriques = new List<object>();
            var faits = new Dictionary<int, long>();
            foreach (var kv in r)
            {
                int id;
                long n = Val.Entier(kv.Value, "IntValue");
                if (kv.Key.StartsWith("crafted.", StringComparison.OrdinalIgnoreCase) && n > 0
                    && int.TryParse(kv.Key.Substring(8), NumberStyles.None, CultureInfo.InvariantCulture, out id) && !kit.Contains(id))
                    faits[id] = n;
            }
            foreach (var kv in faits.OrderByDescending(kv => kv.Value)
                .ThenBy(kv => ObjetsSotf.Nom(kv.Key), StringComparer.Create(new CultureInfo("fr-FR"), true)))
            {
                var o = ObjetsSotf.Decrire(kv.Key);
                o["n"] = kv.Value;
                fabriques.Add(o);
            }
            var vetements = Val.Liste(Interne(zip, "PlayerClothingSystemSaveData.json", "PlayerClothingSystem"), "Clothing")
                .Select(Id).Where(id => id >= 0).Select(id => (object)ObjetsSotf.Decrire(id)).ToList();

            double vieMax = Reel(r, "MaxHealth", 100);
            double requis = Reel(r, "RequiredCurrentStrengthPerLevel");
            Dictionary<string, object> position;
            var pos = r.TryGetValue("player.position", out position) ? Val.Reels(Valeur(position, "FloatArrayValue")) : new double[0];
            var fiche = new Dictionary<string, object>
            {
                { "uuid", "sotf:" + pseudo.ToLowerInvariant() }, { "nom", pseudo }, { "derniere", Date(etat) },
                { "vie", Math.Round(Reel(r, "CurrentHealth"), 1) }, { "vieMax", vieMax > 0 ? vieMax : 100 },
                { "faim", Math.Round(Reel(r, "Fullness"), 1) }, { "soif", Math.Round(Reel(r, "Hydration"), 1) },
                { "repos", Math.Round(Reel(r, "Rest"), 1) }, { "endurance", Math.Round(Reel(r, "Stamina"), 1) },
                { "maladie", Math.Round(Reel(r, "Sickness"), 1) },
                { "force", (long)Reel(r, "StrengthLevel") }, { "forceProgres", requis > 0 ? Math.Min(1, Reel(r, "CurrentStrength") / requis) : 0 },
                { "pos", pos.Length >= 3 ? pos.Select(x => (object)Math.Floor(x)).ToArray() : null },
                { "inventaire", liste }, { "rapide", rapide }, { "mains", mains },
                { "tenu", tenu < 0 ? null : ObjetsSotf.Decrire(tenu) }, { "armure", armure }, { "vetements", vetements },
                { "fabriques", fabriques }
            };
            return fiche;
        }

        static object Valeur(Dictionary<string, object> d, string cle)
        {
            object v;
            return d != null && d.TryGetValue(cle, out v) ? v : null;
        }
    }
}

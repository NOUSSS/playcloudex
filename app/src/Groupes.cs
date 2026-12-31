// Le code, la phrase, la clé d'admin et les identifiants d'un groupe ne partent jamais dans le cloud d'un autre.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cloudex
{
    class Groupe
    {
        public string Nom;
        public string Url, Cle, Salon, Installation;
        public string Site;           // installation par scripts seulement
        public string Dernier;
        public bool ChezMoi;
        public List<InfosServeur> Serveurs = new List<InfosServeur>();
    }

    static class Groupes
    {
        public const string Mien = "mien";
        static readonly Regex Forme = new Regex("^[a-z0-9][a-z0-9-]{0,62}$");

        public static string Dossier(string racine, string nom) { return nom == null ? racine : Path.Combine(racine, "groupes", nom); }

        static string Note(string racine) { return Path.Combine(racine, "app", "groupe.txt"); }

        // Lu avant tout le reste (Chemins) : ne lève jamais d'exception.
        public static string Depart(string racine, string[] args)
        {
            try
            {
                if (args.Contains("--publier-appli")) return null;
                // Lignes de commande de l'admin : jamais sur le dernier groupe affiché.
                bool commande = args.Any(a => a == "--auto" || a == "--synchro-seule" || a.StartsWith("--sortir-sauvegarde="));
                string lien = args.Skip(1).FirstOrDefault(a => LienCloudex.Lire(a) != null);
                string demande = args.FirstOrDefault(a => a.StartsWith("--groupe="));
                if (lien == null && demande != null)
                {
                    demande = demande.Substring("--groupe=".Length);
                    return Forme.IsMatch(demande) && Directory.Exists(Dossier(racine, demande)) ? demande : null;
                }
                string note = File.Exists(Note(racine)) ? File.ReadAllText(Note(racine)).Trim() : "";
                if (commande || !Forme.IsMatch(note) || Lire(racine, note).Serveurs.Count == 0) note = null;
                if (lien == null) return note;
                var vise = PourLien(Tous(racine), note, LienCloudex.Lire(lien));
                return vise == null ? note : vise.Nom;
            }
            catch (Exception) { return null; }
        }

        // Un site ne suffit pas pour y envoyer un code : AjouterAilleurs lui demande d'abord son cloud.
        public static Groupe PourLien(List<Groupe> tous, string actif, string[] lien)
        {
            if (lien == null || lien[0] == null) return null;
            var memes = tous.Where(g => g.Url != null && (g.Installation == lien[2] || lien[2] != null && g.Site == lien[2])).OrderBy(g => g.Nom == actif ? 0 : 1).ToList();
            return memes.FirstOrDefault(g => g.Serveurs.Any(s => s.Id == lien[0])) ?? (lien[1] == null ? null : memes.FirstOrDefault(g => g.Installation == lien[2]));
        }

        public static List<Groupe> Tous(string racine)
        {
            var noms = new List<string> { null };
            string dossier = Path.Combine(racine, "groupes");
            if (Directory.Exists(dossier)) noms.AddRange(Directory.GetDirectories(dossier).Select(Path.GetFileName).Where(n => Forme.IsMatch(n)).OrderBy(n => n, StringComparer.Ordinal));
            return noms.Select(n => Lire(racine, n)).ToList();
        }

        public static Groupe Lire(string racine, string nom)
        {
            string app = Path.Combine(Dossier(racine, nom), "app");
            var g = new Groupe { Nom = nom };
            var c = Connexion.LireFichier(Path.Combine(app, "connexion.txt"));
            c.TryGetValue("url", out g.Url); c.TryGetValue("cle", out g.Cle); c.TryGetValue("salon", out g.Salon);
            g.Installation = Connexion.InstallationDe(g.Url);
            g.Site = Instance.SiteDe(Path.Combine(app, "instance.txt"));
            g.ChezMoi = File.Exists(Path.Combine(app, "cle-admin.json")) && g.Installation != null
                || nom == null && g.Installation == null && File.Exists(Path.Combine(app, "src", "cle-admin.txt"));
            try
            {
                // Le groupe affiché réécrit le sien depuis la mémoire (MesServeurs) : cette lecture peut être en retard.
                string liste = Path.Combine(app, "serveurs.json");
                var d = liste == Chemins.ListeServeurs ? Json.Lire(liste) : Json.LirePrecieux(liste);
                g.Dernier = Json.Texte(d, "dernier");
                g.Serveurs = Json.Dicos(d, "serveurs").Where(s => Creation.IdRecu(s) != null && Json.Texte(s, "code") != null).Select(InfosServeur.Depuis).Where(s => s.JeuConnu).ToList();
            }
            catch (Exception) { }
            return g;
        }

        public static void Retenir(string racine, string nom)
        {
            try
            {
                string note = Note(racine), avant = File.Exists(note) ? File.ReadAllText(note).Trim() : null;
                if (nom == null) { if (avant != null) File.Delete(note); }
                else if (avant != nom) File.WriteAllText(note, nom);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static void Creer(string racine, string nom, string url, string pseudo, string pseudoPalworld)
        {
            string app = Path.Combine(Dossier(racine, nom), "app");
            Directory.CreateDirectory(app);
            string connexion = Path.Combine(app, "connexion.txt"), moi = Path.Combine(app, "moi.json");
            // Un dossier garde son cloud : ses codes et sa phrase ne vont jamais ailleurs.
            if (url != null && !File.Exists(connexion)) File.WriteAllText(connexion, "url=" + url + "\r\n");
            if (!File.Exists(moi)) Json.Ecrire(moi, new Dictionary<string, object> { { "pseudo", pseudo }, { "pseudoPalworld", pseudoPalworld } });
        }

        // Celui déjà noté reste.
        public static void NoterSite(string racine, Groupe g, string site)
        {
            if (site == null || g.Site != null) return;
            g.Site = site;
            string f = Path.Combine(Dossier(racine, g.Nom), "app", "instance.txt");
            var autres = File.Exists(f) ? File.ReadAllLines(f).Where(l => !l.StartsWith("site=")) : new string[0];
            File.WriteAllLines(f, autres.Concat(new[] { "site=" + site }).ToArray());
        }

        public static string NomLibre(string racine, string chez)
        {
            string nom = chez.Replace('.', '-');
            if (nom.Length > 50) nom = nom.Substring(0, 50);
            for (int i = nom == Mien ? 2 : 1; ; i++) if (!Directory.Exists(Dossier(racine, i == 1 ? nom : nom + "-" + i))) return i == 1 ? nom : nom + "-" + i;
        }

        public static string NomMien(string racine)
        {
            string nom = Mien;
            for (int i = 2; File.Exists(Path.Combine(Dossier(racine, nom), "app", "connexion.txt")); i++) nom = Mien + "-" + i;
            return nom;
        }

        // L'état d'abord : sans lui, un monde resté là ne passe pas pour le dernier.
        public static List<string> Deplacer(string de, string vers)
        {
            var restes = new List<string>();
            foreach (var sous in ParServeur)
            {
                if (!Directory.Exists(Path.Combine(de, sous))) continue;
                Directory.CreateDirectory(Path.Combine(vers, sous));
                foreach (var d in Directory.GetDirectories(Path.Combine(de, sous)))
                    try { Directory.Move(d, Path.Combine(vers, sous, Path.GetFileName(d))); }
                    catch (IOException) { restes.Add(d); }
                    catch (UnauthorizedAccessException) { restes.Add(d); }
            }
            return restes;
        }
        public static readonly string[] ParServeur = { Path.Combine("app", "serveurs"), "serveurs", "sauvegardes" };

        public static void Ajouter(string racine, Groupe g, Dictionary<string, object> donnees, string code)
        {
            var s = InfosServeur.Depuis(donnees);
            s.Code = code;
            s.Nom = s.Nom ?? s.Id;
            s.Joignable = Json.Dico(donnees, "relais") != null;
            g.Serveurs = Lire(racine, g.Nom).Serveurs;   // g date peut-être d'une lecture ratée
            g.Serveurs.RemoveAll(x => x.Id == s.Id);
            g.Serveurs.Add(s);
            g.Dernier = s.Id;
            Json.Ecrire(Path.Combine(Dossier(racine, g.Nom), "app", "serveurs.json"),
                new Dictionary<string, object> { { "dernier", g.Dernier }, { "serveurs", g.Serveurs.Select(x => x.VersJson()).ToArray() } });
        }

        // Les mises à jour de l'exe commun viennent toujours de la racine : sinon un code reçu choisirait le programme de ce PC.
        static readonly Lazy<Groupe> racine = new Lazy<Groupe>(() => Lire(Chemins.Racine, null));
        public static string UrlAppli { get { return Chemins.Groupe == null ? Connexion.Url : racine.Value.Url; } }
        public static string CleAppli { get { return Chemins.Groupe == null ? Connexion.Cle : racine.Value.Cle; } }
        public static string CodeAppli
        {
            get
            {
                if (Chemins.Groupe == null) return Connexion.Code;
                var codes = racine.Value.Serveurs.OrderBy(x => x.Id == racine.Value.Dernier ? 0 : 1).Select(x => x.Code).ToList();
                return codes.Count == 0 ? null : codes[refus % codes.Count];
            }
        }

        static int refus;
        public static void CodeAppliRefuse() { refus++; }

        // Une mise à jour qui relance Cloudex ne reprend pas ces options.
        public static bool Passage(string option) { return option == "--creer-site" || option.StartsWith("--ecran=")
            || option.StartsWith("--serveur=") && LienCloudex.Recus.Any(a => a.StartsWith("--groupe=")); }
    }

    partial class FenetrePrincipale
    {
        List<Groupe> autresGroupes;

        List<Groupe> AutresGroupes()
        {
            if (autresGroupes == null) autresGroupes = apercu ? new List<Groupe>() : Groupes.Tous(Chemins.Racine).Where(g => g.Nom != Chemins.Groupe).ToList();
            return autresGroupes;
        }

        // Jamais leur code.
        object[] ServeursAilleurs()
        {
            return AutresGroupes().SelectMany(g => g.Serveurs.Select(s => (object)new Dictionary<string, object>
            {
                { "groupe", g.Nom ?? "" }, { "id", s.Id }, { "nom", s.Nom }, { "jeu", s.Jeu ?? "minecraft" }, { "aMoi", g.ChezMoi }
            })).ToArray();
        }

        bool CreeChezMoi { get { return !apercu && !EstAdmin && Connexion.Prete && (CompteCloudflare.Client != "" || AutresGroupes().Any(g => g.ChezMoi)); } }

        string RefusGroupe()
        {
            if (arretInstallation != null) return "Une installation est en cours. Attends qu'elle finisse.";
            if (majEnCours) return "Cloudex se met à jour. Réessaie dans une minute.";
            if (Occupe || !PeutChanger() || serveur != null || box != null || directEtape != null || packEnCours || majCloudEnCours || entreeEnCours)
                return "Ce PC s'occupe d'un serveur" + (actuel == null ? "" : " (" + actuel.Nom + ")") + ". Réessaie quand il aura fini.";
            return null;
        }

        string OuvrirGroupe(string nom, params string[] args)
        {
            string refus = RefusGroupe();
            if (refus != null) return refus;
            var essai = LienCloudex.Recus.Skip(1).Where(a => a.StartsWith("--interface=") || a.StartsWith("--site-essai=") || a.StartsWith("--port-vue="));
            Journal("[Appli] Passage à un autre groupe de serveurs : Cloudex se relance.");
            Process.Start(File.Exists(Chemins.Exe) ? Chemins.Exe : System.Windows.Forms.Application.ExecutablePath,
                Program.Arguments(essai.Concat(new[] { "--groupe=" + nom }).Concat(args).Concat(new[] { "--redemarrage" })));
            relanceGroupe = true;
            fermetureForcee = true;
            Close();
            return null;
        }

        void DireAilleurs() { DireAuSite(new Dictionary<string, object> { { "cloudex", "ailleurs" }, { "liste", ServeursAilleurs() } }); }

        void DireAuSite(Dictionary<string, object> message)
        {
            if (surSite && sitePret && vue != null && vue.CoreWebView2 != null) vue.CoreWebView2.PostWebMessageAsJson(Json.Serialiseur.Serialize(message));
        }

        string OuvrirAilleurs(string groupe, string id)
        {
            var g = AutresGroupes().FirstOrDefault(x => (x.Nom ?? "") == (groupe ?? ""));
            if (g == null || !g.Serveurs.Any(s => s.Id == id)) return "Ce PC ne connaît pas ce serveur.";
            return OuvrirGroupe(g.Nom, "--serveur=" + id);
        }

        string CreerChezMoi()
        {
            string refus = RefusGroupe();
            if (refus != null) return refus;
            var g = AutresGroupes().FirstOrDefault(x => x.ChezMoi);
            if (g != null) return g.Serveurs.Count > 0 ? OuvrirGroupe(g.Nom, "--creer-site") : OuvrirGroupe(g.Nom, "--ecran=creation");
            if (CompteCloudflare.Client == "") return "Cette version de Cloudex ne sait pas créer de serveur ici.";
            string mien = Groupes.NomMien(Chemins.Racine);
            Groupes.Creer(Chemins.Racine, mien, null, moi.Pseudo, moi.PseudoPalworld);
            return OuvrirGroupe(mien, "--ecran=connexion");
        }

        void RangerMondes(string avant)
        {
            try
            {
                if (!Groupes.ParServeur.Any(x => Directory.Exists(Path.Combine(Chemins.RacineGroupe, x)) && Directory.GetDirectories(Path.Combine(Chemins.RacineGroupe, x)).Length > 0)) return;
                string vers = Groupes.Dossier(Chemins.Racine, NouveauGroupe(Connexion.InstallationDe(avant) ?? "avant", avant).Nom);
                var restes = Groupes.Deplacer(Chemins.RacineGroupe, vers);
                File.WriteAllText(Path.Combine(vers, "app", "serveurs", "confiance-reprise.txt"), "");
                Journal("[Appli] Les mondes du cloud d'avant sont rangés dans « " + vers + " »." + (restes.Count == 0 ? "" : " Restés en place : " + string.Join(", ", restes) + "."));
            }
            catch (IOException ex) { Journal("[Appli] Les mondes du cloud d'avant n'ont pas pu être rangés : " + ex.Message); }
            catch (UnauthorizedAccessException ex) { Journal("[Appli] Les mondes du cloud d'avant n'ont pas pu être rangés : " + ex.Message); }
        }

        void RevenirAuGroupe()
        {
            if (arretInstallation != null) arretInstallation.Cancel();
            var retour = AutresGroupes().Where(x => x.Serveurs.Count > 0).ToList();
            if (retour.Count == 0 || MesServeurs.Liste.Count > 0) return;
            arretInstallation = null;
            string nom = Groupes.Depart(Chemins.Racine, new[] { "" });
            var g = retour.FirstOrDefault(x => x.Nom == nom) ?? retour[0];
            string refus = OuvrirGroupe(g.Nom);
            if (refus != null) MontrerRefus(refus);
        }

        void MontrerRefus(string refus)
        {
            if (rangee) Bulle(refus);
            else if (surSite) DireAuSite(new Dictionary<string, object> { { "cloudex", "refus" }, { "texte", refus } });
            else Poster(new Dictionary<string, object> { { "type", "lienServeur" }, { "titre", "Pas tout de suite" }, { "refus", refus } });
        }

        async Task<Tuple<string, bool>> AjouterAilleurs(string texte, string installation, bool duLien, bool ouvrir = true)
        {
            Func<string, Tuple<string, bool>> non = e => Tuple.Create(e, false);
            string code = texte.ToUpperInvariant(), site = Connexion.EstSite(installation) ? installation : null, url;
            if (site == null) url = Connexion.AdresseDe(installation);
            else if (Compte.EstPhrase(texte)) return non("Il faut le lien d'invitation du serveur.");
            else
            {
                try { url = await Task.Run(() => Connexion.DemanderAdresse(site, code)); }
                catch (Exception ex) { return non("Impossible de joindre le cloud de ton pote. " + ex.Message); }
                if (url == null) return non(Connexion.Refusee);
            }
            // Par l'adresse du cloud seulement : un nom de site, chacun peut se le donner.
            var g = AutresGroupes().Where(x => Connexion.MemeCloud(x.Url, url)).OrderByDescending(x => x.Serveurs.Count).FirstOrDefault();
            string refus = RefusGroupe();
            if (Compte.EstPhrase(texte))
            {
                if (duLien) return non(Inconnu);
                if (refus != null) return non(refus);
                if (g != null && g.Serveurs.Count > 0) return non("Ouvre d'abord « " + g.Serveurs[0].Nom + " », puis tape ta phrase là-bas.");
                string nom = (g ?? NouveauGroupe(installation, url)).Nom;
                File.WriteAllText(Path.Combine(Groupes.Dossier(Chemins.Racine, nom), "app", "invitation.txt"), texte);
                PlusTard(1, () => { string r = OuvrirGroupe(nom); if (r != null) MontrerRefus(r); });
                return Tuple.Create((string)null, true);
            }
            ReponseNuage rep;
            string siteDuCloud = null;
            try
            {
                rep = await Task.Run(() => Nuage.Appeler("GET", "/serveur", null, null, null, 15000, code, url));
                if (site != null && !Connexion.MemeCloud(url)) siteDuCloud = await Task.Run(() => Instance.SiteDuCloud(code, url));
            }
            catch (ServeurSupprimeException ex) { return non("« " + (ex.Nom ?? "Ce serveur") + " » a été supprimé par l'admin."); }
            catch (AccesRefuseException) { return non(Connexion.Refusee); }
            catch (Exception ex) { return non("Impossible de joindre le cloud de ton pote. " + ex.Message); }
            string id = Creation.IdRecu(rep.Donnees), serveurNom = Json.Texte(rep.Donnees, "nom") ?? id;
            if (!rep.Ok || id == null) return non(Connexion.Refusee);
            if (!InfosServeur.Depuis(rep.Donnees).JeuConnu) return non("Cloudex ne fait plus tourner le jeu de ce serveur.");
            if (duLien && System.Windows.Forms.MessageBox.Show(this, "Ajouter « " + NomCourt(serveurNom) + " » à tes serveurs ?\n\nIl est chez « " + NomCourt(installation) + " ». Son monde, ses plugins et ses mods pourront se lancer sur ce PC. Réponds oui si tu connais la personne qui t'a invité.", Chemins.NomAppli,
                    System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button2) != System.Windows.Forms.DialogResult.Yes)
            {
                LienRefuse();
                return Tuple.Create((string)null, false);
            }
            if (Connexion.MemeCloud(url))   // le cloud d'ici, sous un site que ce PC ne connaissait pas
            {
                var ici = new InfosServeur { Id = id, Code = code };
                ici.MajDepuis(rep.Donnees);
                if (duLien) NoterConfiance(NoteConfianceDe(id), Connexion.Url);
                if (duLien && LienCloudex.Relie(lienAjoute)) RelierNavigateur(id);
                AjouterServeur(ici);
                return Tuple.Create((string)null, false);
            }
            if (g == null) g = AutresGroupes().FirstOrDefault(x => Connexion.MemeCloud(x.Url, url));   // créé pendant la question
            if (g == null) g = NouveauGroupe(installation, url);
            Groupes.NoterSite(Chemins.Racine, g, siteDuCloud);
            Groupes.Ajouter(Chemins.Racine, g, rep.Donnees, code);
            if (duLien) NoterConfiance(Path.Combine(Groupes.Dossier(Chemins.Racine, g.Nom), "app", "serveurs", id, "confiance.txt"), g.Url);
            Journal("[Appli] Serveur ajouté dans un autre groupe : " + serveurNom + ".");
            EnvoyerEtat();
            DireAilleurs();
            if (!ouvrir || RefusGroupe() != null) return Tuple.Create((string)null, false);
            string vers = g.Nom;
            var mene = duLien ? Groupes.PourLien(Groupes.Tous(Chemins.Racine), Chemins.Groupe, LienCloudex.Lire(lienAjoute)) : null;
            string avec = mene != null && mene.Nom == vers ? lienAjoute : "--serveur=" + id;
            // La réponse part d'abord vers la page qui l'attend.
            PlusTard(1, () => { string r = OuvrirGroupe(vers, avec); if (r != null) MontrerRefus(r); });
            return Tuple.Create((string)null, true);
        }

        Groupe NouveauGroupe(string chez, string url)
        {
            var g = new Groupe { Nom = Groupes.NomLibre(Chemins.Racine, chez), Url = url, Installation = Connexion.InstallationDe(url) };
            Groupes.Creer(Chemins.Racine, g.Nom, url, moi.Pseudo, moi.PseudoPalworld);
            AutresGroupes().Add(g);
            return g;
        }

        string lienAjoute;

        const string Inconnu = "Ce Cloudex ne connaît pas encore ce serveur. Demande un lien d'invitation à ton pote.";

        void OrdresGroupes()
        {
            ordres["creerChezMoi"] = a =>
            {
                string refus = RefusGroupe();
                if (refus != null) throw new OrdreRefuse(refus);
                PlusTard(1, () => { string r = CreerChezMoi(); if (r != null) MontrerRefus(r); });
                return Fait();
            };
            ordresSansServeur.Add("creerChezMoi");
            ordresSi["creerChezMoi"] = () => CreeChezMoi;
        }
    }
}

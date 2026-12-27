// Celui qui héberge reçoit les joueurs chez lui, sans relais. Avant de réserver, Cloudex ouvre le port sur la
// box, y écoute et demande au Worker de s'y connecter (/direct/essai). Fermé : l'hôte voit quoi régler.
// Serveur prêt : le Worker fait viser la box par l'adresse (/direct), puis surveillance.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cloudex
{
    static class EssaiBox
    {
        public class Constat
        {
            public string RaisonBox;            // pourquoi la box n'a pas ouvert (upnp, ip, port-pris), ou null
            public string IpBox;                // IPv4 que la box dit avoir, si elle a ouvert
            public string IpVue, Ip6Vue;        // adresses d'où le Worker a vu ce PC
            public bool Joint4, Joint6;         // le Worker est entré, en IPv4 ou en IPv6
            public bool Locale;                 // ... mais son adresse arrive ici remplacée par une adresse locale
            public string Fai;                  // free, orange, sfr, bouygues, free-mobile ou null
            public bool Vpn, Muet;              // VPN actif ; Muet : le Worker n'a répondu ni en IPv4 ni en IPv6
            public string Passerelle;
            public Box.Ouverture Ouverture;
        }

        // null : les joueurs peuvent entrer, ou l'essai n'a rien pu dire. Sinon : ipv6 (seulement en IPv6),
        // upnp (réglage de la box), port (pris par un autre appareil), ip (IPv4 partagée par l'opérateur),
        // mobile, vpn, ferme (ouvert, mais rien n'arrive), adresse-locale (la garde à l'entrée ne verrait pas qui vient).
        public static string Conclure(Constat c)
        {
            if (c.Locale) return "adresse-locale";
            if (c.Joint4 || c.Muet) return null;
            if (c.Joint6) return "ipv6";
            if (c.Vpn && (c.IpBox == null || c.IpBox != c.IpVue)) return "vpn";
            if (c.Fai == "free-mobile") return "mobile";
            if (c.RaisonBox == "port-pris") return "port";
            // La box a ouvert le port, mais l'adresse d'Internet n'est pas la sienne : partagée. Free ne donne
            // qu'un quart des ports d'une IPv4 partagée : la box dit oui et rien n'arrive.
            if (c.RaisonBox == "ip") return "ip";
            if (c.RaisonBox == null && (c.IpBox != c.IpVue || c.Fai == "free")) return "ip";
            return c.RaisonBox == null ? "ferme" : "upnp";
        }

        // Réglé pendant que la fenêtre est ouverte, Cloudex le voit tout seul.
        public static bool SeRegle(string cas) { return cas != "mobile" && cas != "ipv6"; }

        // Où régler ça ; null : rien à ouvrir.
        public static string Page(string cas, string fai, string passerelle)
        {
            if (cas == "ip") return fai == "free" ? "https://subscribe.free.fr/login/" : null;
            if (cas != "upnp" && cas != "port" && cas != "ferme" && cas != "adresse-locale") return null;
            if (fai == "free") return "http://mafreebox.freebox.fr/";
            if (fai == "bouygues") return "https://mabbox.bytel.fr/";
            return passerelle == null ? null : "http://" + passerelle + "/";
        }

        // Hors du fil de l'interface (10 s quand la box ne répond pas). ipv6 : essayé si l'IPv4 ne laisse
        // pas entrer. Une box qui a refusé l'UPnP est quand même essayée : port ouvert à la main, ou PC sans box.
        public static Constat Faire(string code, int externe, int interne, bool ipv6, Action<string> journal)
        {
            var c = new Constat();
            string ipLocale = null;
            try { ipLocale = ConnexionDirecte.IpLocale(); c.Passerelle = Box.Passerelle(ipLocale); }
            catch (Exception) { c.Muet = true; return c; }   // pas de réseau : la réservation le dira
            try { c.Ouverture = ConnexionDirecte.Ouvrir("TCP", externe, interne, ipLocale, journal, c.Passerelle); c.IpBox = c.Ouverture.IpExterne; }
            catch (InvalidOperationException ex) { c.RaisonBox = ex.Message; }
            catch (Exception ex) { c.RaisonBox = "upnp"; journal(ex.Message); }
            var octets = new byte[16];
            using (var g = RandomNumberGenerator.Create()) g.GetBytes(octets);
            string mot = BitConverter.ToString(octets).Replace("-", "").ToLowerInvariant();
            TcpListener ecoute;
            try { ecoute = Ecouter(interne); }
            catch (SocketException) { c.Muet = true; journal("port " + interne + " déjà pris sur ce PC"); return c; }
            var publiques = new HashSet<AddressFamily>();
            try
            {
                Task.Run(() => Repondre(ecoute, mot, publiques));
                var r = Essayer(AddressFamily.InterNetwork, code, externe, mot, journal);
                bool repondu = r != null;
                if (r != null) { c.IpVue = Json.Texte(r, "ip"); c.Joint4 = Json.Vrai(r, "joignable"); c.Fai = Json.Texte(r, "fai"); }
                if (!c.Joint4 && ipv6)
                {
                    r = Essayer(AddressFamily.InterNetworkV6, code, interne, mot, journal);   // sans traduction de port en IPv6
                    if (r != null)
                    {
                        repondu = true;
                        c.Ip6Vue = Json.Texte(r, "ip");
                        c.Joint6 = Json.Vrai(r, "joignable");
                        c.Fai = c.Fai ?? Json.Texte(r, "fai");
                    }
                }
                c.Muet = !repondu;
                lock (publiques) c.Locale = c.Joint4 && !publiques.Contains(AddressFamily.InterNetwork) || c.Joint6 && !publiques.Contains(AddressFamily.InterNetworkV6);
            }
            finally { ecoute.Stop(); }
            if (!c.Joint4 && !c.Joint6) c.Vpn = DiagnosticAdresse.VpnActif() != null;
            journal(c.Joint4 ? "le port " + externe + " répond depuis Internet" : c.Joint6 ? "le port " + externe + " répond depuis Internet, en IPv6 seulement"
                : c.Muet ? "essai impossible, le cloud ne répond pas" : "le port " + externe + " ne répond pas depuis Internet");
            return c;
        }

        // IPv4 et IPv6 sur la même prise ; IPv4 seule si Windows n'a pas l'IPv6.
        static TcpListener Ecouter(int port)
        {
            TcpListener l = null;
            try
            {
                l = new TcpListener(IPAddress.IPv6Any, port);
                l.Server.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.IPv6Only, false);
                l.Start();
                return l;
            }
            catch (SocketException) { if (l != null) l.Stop(); }
            l = new TcpListener(IPAddress.Any, port);
            l.Start();
            return l;
        }

        // Donne le mot à chacun sans rien attendre de lui. « publiques » : familles d'où quelqu'un est venu avec une
        // adresse d'Internet.
        static void Repondre(TcpListener ecoute, string mot, HashSet<AddressFamily> publiques)
        {
            byte[] octets = Encoding.ASCII.GetBytes(mot + "\n");
            // Fermés plus tard : le mot arrive avant la fermeture, l'autre bout ferme le premier.
            var servis = new Queue<Socket>();
            try
            {
                while (true)
                    try
                    {
                        var client = ecoute.AcceptSocket();
                        servis.Enqueue(client);
                        if (servis.Count > 100) servis.Dequeue().Close();
                        IPAddress de = ((IPEndPoint)client.RemoteEndPoint).Address;
                        if (de.IsIPv4MappedToIPv6) de = de.MapToIPv4();
                        if (Publique(de)) lock (publiques) publiques.Add(de.AddressFamily);
                        client.SendTimeout = 2000;
                        client.Send(octets);
                        client.Shutdown(SocketShutdown.Send);
                    }
                    catch (SocketException) { Thread.Sleep(20); }     // ce client-là est parti, ou écoute arrêtée : dit au tour suivant
                    catch (InvalidOperationException) { return; }     // écoute arrêtée
            }
            finally { foreach (var s in servis) s.Close(); }
        }

        static bool Publique(IPAddress a)
        {
            if (a.AddressFamily == AddressFamily.InterNetwork) return !Box.Privee(a.ToString());
            return !IPAddress.IsLoopback(a) && !a.IsIPv6LinkLocal && !a.IsIPv6SiteLocal && (a.GetAddressBytes()[0] & 0xFE) != 0xFC;
        }

        static Dictionary<string, object> Essayer(AddressFamily famille, string code, int port, string mot, Action<string> journal)
        {
            try
            {
                var r = Nuage.AppelerPar(famille, "POST", "/direct/essai", new Dictionary<string, object> { { "port", port }, { "mot", mot } }, 15000, code);
                return r != null && Json.Vrai(r.Donnees, "ok") ? r.Donnees : null;
            }
            catch (Exception ex) { journal((famille == AddressFamily.InterNetwork ? "IPv4 : " : "IPv6 : ") + ex.Message); return null; }
        }
    }

    partial class FenetrePrincipale
    {
        const int MinutesBoxVerifiee = 30;       // un essai réussi vaut pour les lancements qui suivent
        const int SecondesEntreEssais = 6;

        Dictionary<string, object> box;          // fenêtre « ta box » : essai, bloque, regle ; null : rien
        Action boxSuite;                         // ce qui attend la box (héberger, prendre la main)
        int boxEssai;                            // change à chaque essai, annulation ou passage outre : l'ancien s'arrête
        bool boxPassee, boxIpv6Accepte, boxPrise;
        bool boxLocale;                          // dernier essai : les joueurs arriveraient avec une adresse locale
        bool boxALaMain;                         // le Worker est entré sans que la box ait rien ouvert : port ouvert à la main
        string boxOutre;                         // « Jouer seul » choisi en prenant la main : pas redemandé au lancement
        string boxIp, boxIp6, boxPour, boxPage;  // adresses vues par le Worker, serveur essayé, page à ouvrir
        DateTime boxQuand;

        // Ce serveur a une adresse : ses ports s'ouvrent sur la box de celui qui héberge.
        bool AvecAdresse { get { return actuel != null && actuel.Joignable && !options.SansAdresse; } }

        int PortEmplacement(string sorte)
        {
            try { return (int)Json.Nombre(Json.Lire(Ici.Ports), sorte); }
            catch { return 0; }
        }

        bool BoxAVerifier()
        {
            return AvecAdresse && !boxPassee && !options.Auto
                && !(boxPour == actuel.Id && (DateTime.Now - boxQuand).TotalMinutes < MinutesBoxVerifiee);
        }

        // À l'arrêt : les joueurs entraient, la box n'est pas réessayée avant le lancement suivant.
        void NoterBoxOuverte()
        {
            if (directEtat != "actif" || actuel == null) return;
            boxPour = actuel.Id;
            boxQuand = DateTime.Now;
        }

        // Essaie la box, puis fait la suite. Fermée : l'essai se refait tout seul, 20 minutes au plus.
        // prise : prise de main. Un autre PC de la maison peut tenir le port jusqu'à son arrêt : l'essai se
        // refait au lancement.
        async void VerifierBox(Action suite, bool prise = false)
        {
            if (box != null) return;
            int n = ++boxEssai;
            string id = actuel.Id, code = actuel.Code;
            bool pal = EstPalworld;
            int externe = PortEmplacement(pal ? "bedrock" : "java"), interne = pal ? Palworld.PortJeu : port;
            if (externe <= 0) { PasserBox(suite); return; }
            boxSuite = suite;
            boxPrise = prise;
            boxOutre = null;
            box = new Dictionary<string, object> { { "etat", "essai" } };
            if (directEtape != null) directEtape = "port";
            EnvoyerEtat();
            DateTime debut = DateTime.Now;
            bool montree = false;
            string dernier = null, parefeuAutre = null;
            while (true)
            {
                var etapes = new List<string>();
                bool parefeu = await Task.Run(() => ConnexionDirecte.ParefeuPret(pal));
                EssaiBox.Constat c = null;
                string cas = "parefeu";
                if (parefeu)
                {
                    c = await Task.Run(() => EssaiBox.Faire(code, externe, interne, !pal, etapes.Add));
                    if (pal) c.Locale = false;   // pas de garde à l'entrée : l'adresse des joueurs n'y sert pas
                    cas = EssaiBox.Conclure(c);
                    if (cas == "ferme" && cas != dernier) parefeuAutre = await Task.Run(() => Protections.Parefeu(t => Ui(() => Journal("[Appli] " + t))));
                    if (prise && cas == "port" && n == boxEssai) { PasserBox(suite); return; }
                }
                // Le port ne reste ouvert que si on lance ; Palworld joue en UDP, demandé à la box plus tard.
                Box.Ouverture o = c == null ? null : c.Ouverture;
                if (n != boxEssai || actuel == null || actuel.Id != id || etat != Etat.Arrete || jeton != null)
                {
                    if (o != null) { var t = Task.Run(() => ConnexionDirecte.Fermer(o)); }
                    if (n == boxEssai) FermerBox();
                    return;
                }
                if (cas != dernier || !montree) foreach (var e in etapes) Journal("[Appli] Ta box, " + e);
                dernier = cas;
                if (c != null) { boxIp = c.Joint4 ? c.IpVue : null; boxIp6 = c.Joint6 ? c.Ip6Vue : null; }
                boxALaMain = c != null && c.Joint4 && o == null;
                if (c != null && (c.Joint4 || c.Joint6)) boxLocale = c.Locale;
                if (o != null && (cas != null && cas != "ipv6" || pal)) { var t = Task.Run(() => ConnexionDirecte.Fermer(o)); }
                else if (o != null) directOuverture = o;
                if (cas == null || cas == "ipv6" && boxIpv6Accepte)
                {
                    if (pal || c.Joint4 || c.Joint6) { boxPour = id; boxQuand = DateTime.Now; }   // essai muet : refait au lancement suivant
                    if (montree)
                    {
                        box["etat"] = "regle";
                        EnvoyerEtat();
                        await Task.Delay(1800);
                        if (n != boxEssai) return;
                    }
                    PasserBox(suite);
                    return;
                }
                boxPage = c == null ? null : EssaiBox.Page(cas, c.Fai, c.Passerelle);
                box = new Dictionary<string, object> {
                    { "etat", "bloque" }, { "cas", cas }, { "fai", c == null ? null : c.Fai }, { "page", boxPage != null }, { "adresse", boxPage },
                    { "externe", externe }, { "interne", interne }, { "proto", pal ? "TCP et UDP" : "TCP" }, { "ip", LocaleOuNull() },
                    { "parefeu", cas == "ferme" ? parefeuAutre : null } };
                directEtape = null;
                if (!montree) Journal("[Appli] Tes potes ne pourraient pas entrer (" + cas + ") : serveur pas lancé.");
                montree = true;
                EnvoyerEtat();
                if (!EssaiBox.SeRegle(cas)) return;   // la fenêtre reste
                if ((DateTime.Now - debut).TotalMinutes > 20) { box["fini"] = true; EnvoyerEtat(); return; }
                await Task.Delay(SecondesEntreEssais * 1000);
                if (n != boxEssai) return;
            }
        }

        // Pour la page : « reglage » pendant que Windows demande son accord (cas parefeu).
        Dictionary<string, object> BoxPourPage()
        {
            if (box != null) box["reglage"] = reglageDirectEnCours;
            return box;
        }

        Dictionary<string, object> antivirus;    // celui d'un autre éditeur, et ce qu'il doit laisser tranquille
        bool antivirusLu;

        // Lu une fois en arrière-plan ; l'état suivant le porte.
        Dictionary<string, object> AntivirusPourPage()
        {
            if (antivirusLu) return antivirus;
            antivirusLu = true;
            Task.Run(() =>
            {
                string nom = Protections.Antivirus(t => Ui(() => Journal("[Appli] " + t)));
                if (nom != null) Ui(() => { antivirus = new Dictionary<string, object> { { "nom", nom }, { "dossiers", Corrections.AExclure() } }; EnvoyerEtat(); });
            });
            return null;
        }

        static string LocaleOuNull()
        {
            try { return ConnexionDirecte.IpLocale(); }
            catch { return null; }
        }

        void PasserBox(Action suite)
        {
            boxEssai++;
            box = null;
            boxSuite = null;
            boxPassee = true;
            try { suite(); }
            finally { boxPassee = false; }
            EnvoyerEtat();
        }

        // « Annuler ».
        void FermerBox()
        {
            boxEssai++;
            box = null;
            boxSuite = null;
            directEtape = null;
            FermerDirect();
            EnvoyerEtat();
        }

        // « Réessayer », quand l'essai ne se refait plus tout seul.
        void RevoirBox()
        {
            if (box == null || boxSuite == null || !Json.Vrai(box, "fini")) return;
            Action suite = boxSuite;
            box = null;
            VerifierBox(suite, boxPrise);
        }

        // « Jouer seul », ou « Héberger » quand on n'entre qu'en IPv6.
        void PasserOutre()
        {
            if (box == null || boxSuite == null || Json.Texte(box, "etat") != "bloque") return;
            if (Json.Texte(box, "cas") == "ipv6") { boxIpv6Accepte = true; boxPour = actuel.Id; boxQuand = DateTime.Now; }
            if (boxPrise) boxOutre = actuel.Id;
            PasserBox(boxSuite);
        }

        // La place est à nous (prise de main) : lancer, sans redemander ce que l'hôte a déjà tranché.
        void DemarrerApresPassage()
        {
            boxPassee = boxOutre == actuel.Id;
            boxOutre = null;
            try { Demarrer(); }
            finally { boxPassee = false; }
        }

        // Prise de main qui n'aboutit pas : le port ouvert par l'essai se referme.
        void OublierBox()
        {
            boxOutre = null;
            if (serveur == null && jeton == null) FermerDirect();
        }

        void OuvrirPageBox()
        {
            if (box == null || boxPage == null) return;
            try { Process.Start(new ProcessStartInfo(boxPage) { UseShellExecute = true }); }
            catch (Exception ex) { Journal("[Appli] Page de la box pas ouverte : " + ex.Message); }
        }

        // ---------------------------------------------------------------- une fois le serveur prêt

        // Serveur lancé, pas encore prêt : rien à connecter, l'adresse suivra (OuvrirAuxJoueurs).
        void PreparerAdresse()
        {
            directAvertiPour = null;
            diagnostiquerAdresse = () => Ui(EssayerDirect);
            InfoAdresse("connexion", "Ton adresse s'ouvre dès que le serveur est prêt…");
            string code = actuel.Code;
            if (!EstPalworld && portBedrock > 0) Task.Run(() => SynchroDns(code, null, null, true));
        }

        // Minecraft : quelqu'un trie à l'entrée, et voit d'où viennent les joueurs. Palworld : son mot de passe suffit.
        bool GardeEnPlace { get { return EstPalworld || directPrevu && gardeDirect && !boxLocale; } }

        // Serveur prêt. « garde » : Windows laisse entrer et le plugin Cloudex trie à l'entrée ; sans elle,
        // le serveur reste fermé à Internet.
        void OuvrirAuxJoueurs(bool garde)
        {
            if (garde && GardeEnPlace) { EssayerDirect(); SurveillerDirect(serveur); return; }
            FermerDirect();
            directEtat = "bloque";
            directRaison = garde || directRaison == "adresse-locale" ? "adresse-locale" : directRaison == "garde" || directPrevu ? "garde" : "parefeu";
            directEtape = null;
            souciAdresse = SouciBox(directRaison);
            Journal("[Appli] Tes potes ne peuvent pas entrer : " + ConnexionDirecte.Texte(directRaison) + ".");
            InfoAdresse("erreur", souciAdresse.Probleme);
            Signal();
        }

        bool directEnCours;
        string directAvertiPour;   // l'avertissement déjà écrit au journal (une fois par raison)

        // Ports ouverts sur la box, puis le Worker fait viser la box par l'adresse et dit si on y entre.
        async void EssayerDirect()
        {
            string j = jeton;
            Process p = serveur;
            if (j == null || p == null || directEnCours || !AvecAdresse || !GardeEnPlace) return;
            directEnCours = true;
            bool pal = EstPalworld;
            string proto = pal ? "UDP" : "TCP", raison = null;
            int externe = PortEmplacement(pal ? "bedrock" : "java"), interne = pal ? Palworld.PortJeu : port;
            bool vise = false, joint = false;
            Func<bool> fini = () => serveur != p || jeton != j;
            // Un autre lancement a pris la suite : le même port de la box est maintenant le sien.
            Func<bool> portRepris = () => serveur != p && (serveur != null || demarrageEnCours);
            bool premier = directEtat != "actif";
            directEtat = premier ? "essai" : "actif";
            directRaison = null;
            if (directEtape != null) directEtape = "verif";
            EnvoyerEtat();
            // En IPv4 : sans l'UPnP, l'adresse de la box est celle d'où vient l'appel.
            Func<Dictionary<string, object>, Task<ReponseNuage>> dire = x =>
                Task.Run(() => Nuage.AppelerPar(AddressFamily.InterNetwork, "POST", "/direct", x, 45000) ?? Nuage.Appeler("POST", "/direct", x, null, null, 45000));
            Action entrent = () =>
            {
                directEtat = "actif";
                directRaison = null;
                if (directAvertiPour != "") Journal("[Appli] Tes potes entrent directement chez toi : personne entre vous.");
                directAvertiPour = "";
                if (directEtape != null) directEtape = "fini";
                InfoAdresse("ok", "Adresse prête, tes potes peuvent se connecter.");
            };
            // L'adresse seule, avant le reste. ip : celle que la box dit avoir, null sans réponse d'elle.
            Func<string, Task<bool>> annoncer = async ip =>
            {
                var x = new Dictionary<string, object> { { "jeton", j }, { "port", externe }, { "udp", pal } };
                if (ip != null) x["ip"] = ip;
                if (boxIp6 != null) x["ip6"] = boxIp6;
                var d = (await dire(x)).Donnees;
                bool entre = !fini() && Json.Vrai(d, "direct") && Json.Vrai(d, "joignable");
                if (entre) entrent();
                return entre;
            };
            try
            {
                // Port ouvert à la main : l'adresse n'attend pas une box qui ne répondra sans doute pas.
                bool annoncee = premier && boxALaMain && await annoncer(null);
                if (fini()) { if (!portRepris()) FermerDirect(); return; }
                if (premier) boxALaMain = annoncee;
                string ipLocale = await Task.Run(() => ConnexionDirecte.IpLocale());
                var etapes = new List<string>();
                Box.Ouverture o = null;
                try { o = await Task.Run(() => ConnexionDirecte.Ouvrir(proto, externe, interne, ipLocale, etapes.Add)); }
                catch (InvalidOperationException ex) { raison = ex.Message; }   // ouvert à la main, peut-être : le Worker le dira
                foreach (var e in etapes) Journal("[Appli] Ta box, " + e);
                if (o != null)
                {
                    if (fini()) { if (!portRepris()) { var t = Task.Run(() => ConnexionDirecte.Fermer(o)); } return; }
                    directOuverture = o;
                    // Au lancement, Java d'abord : l'adresse n'attend pas le 25565 ni Bedrock, longs à
                    // vérifier. Ils suivent juste après.
                    if (premier && !pal && !annoncee)
                    {
                        await annoncer(o.IpExterne);
                        if (fini()) { if (!portRepris()) FermerDirect(); return; }
                    }
                    if (!pal) await OuvrirEnPlus(o, interne, ipLocale, fini, portRepris);
                    if (fini()) { if (!portRepris()) FermerDirect(); return; }
                }
                var corps = new Dictionary<string, object> { { "jeton", j }, { "port", externe }, { "udp", pal }, { "port25565", direct25565 != null } };
                if (o != null) corps["ip"] = o.IpExterne;
                if (boxIp6 != null) corps["ip6"] = boxIp6;
                if (!pal && portBedrock > 0 && bedrockReseau) corps["portBedrock"] = portBedrock;
                var r = await dire(corps);
                vise = Json.Vrai(r.Donnees, "direct");
                joint = vise && Json.Vrai(r.Donnees, "joignable");
                if (joint) raison = null;
                else raison = raison ?? Json.Texte(r.Donnees, "raison") ?? (Json.Vrai(r.Donnees, "perdu") ? "perdu" : "injoignable");
                if (directBedrock != null)
                {
                    directBedrockVerifie = Json.Vrai(r.Donnees, "bedrock");
                    if (directBedrockVerifie) MajAnnonceBedrock();
                    else Journal("[Appli] Le port Bedrock " + portBedrock + " ne répond pas depuis Internet : les joueurs Bedrock ne peuvent pas entrer pour l'instant.");
                }
            }
            catch (Exception ex)
            {
                raison = "erreur";
                Journal("[Appli] Connexion directe : " + ex.Message);
            }
            finally { directEnCours = false; }
            if (fini()) return;   // FinServeur a refermé la box, /liberer a rangé l'adresse
            directEtat = joint ? "actif" : "bloque";
            directRaison = raison;
            dernierEssaiDirect = DateTime.Now;
            directEtape = joint && directEtape != null ? "fini" : null;
            string avant = souciAdresse == null ? null : souciAdresse.Code;
            souciAdresse = joint ? null : SouciBox(raison);
            if (joint) entrent();
            else
            {
                if (directAvertiPour != raison) Journal("[Appli] Tes potes ne peuvent pas entrer (" + ConnexionDirecte.Texte(raison) + "). Cloudex réessaie tout seul.");
                directAvertiPour = raison;
                InfoAdresse("erreur", souciAdresse.Probleme);
            }
            if (avant != (souciAdresse == null ? null : souciAdresse.Code)) Signal();
            EnvoyerEtat();
        }

        // 25565 (jeux qui ne lisent pas le SRV) et le port Bedrock, en plus du port Java. Refusés : sans gravité.
        async Task OuvrirEnPlus(Box.Ouverture o, int interne, string ipLocale, Func<bool> fini, Func<bool> portRepris)
        {
            var notes = new List<string>();
            if (direct25565 == null)
            {
                var x = await Task.Run(() => ConnexionDirecte.Ouvrir25565(interne, o, ipLocale, notes.Add));
                if (fini()) { if (x != null && !portRepris()) { var t = Task.Run(() => ConnexionDirecte.Fermer(x)); } return; }
                direct25565 = x;
            }
            if (directBedrock == null && portBedrock > 0 && bedrockReseau)
            {
                int pb = portBedrock;
                var x = await Task.Run(() => ConnexionDirecte.OuvrirBedrock(pb, o, ipLocale, notes.Add));
                if (!fini()) directBedrock = x;
                else if (x != null && !portRepris()) foreach (var y in x) { var z = y; var t = Task.Run(() => ConnexionDirecte.Fermer(z)); }
            }
            foreach (var n in notes) Journal(n);
        }

        static DiagnosticAdresse.Resultat SouciBox(string raison)
        {
            if (raison == "parefeu")
                return new DiagnosticAdresse.Resultat { Code = "parefeu", Probleme = "Windows bloque tes potes.", Raison = "Son pare-feu ne laisse entrer personne.",
                    Solution = "Relance le serveur et réponds « Oui » à Windows." };
            string texte = ConnexionDirecte.Texte(raison);
            return new DiagnosticAdresse.Resultat { Code = "box", Probleme = "Tes potes ne peuvent pas entrer.",
                Raison = texte.Substring(0, 1).ToUpperInvariant() + texte.Substring(1) + ".",
                Solution = "Relance le serveur : Cloudex te montre quoi régler sur ta box." };
        }

        // Toutes les minutes : ports redemandés à la box avant la fin de leur durée, adresse redonnée quand
        // la box change d'IP ou que le Worker l'a rangée (coupure d'internet), nouvel essai quand on n'entre pas.
        async void SurveillerDirect(Process p)
        {
            DateTime renouvele = DateTime.Now;
            while (true)
            {
                await Task.Delay(TimeSpan.FromMinutes(1));
                if (serveur != p || etat != Etat.EnLigne) return;
                if (directEnCours) continue;
                double depuis = (DateTime.Now - dernierEssaiDirect).TotalMinutes;
                var chezWorker = Json.Dico(distant, "direct");
                bool ferme = directEtat != "actif" || chezWorker == null || Json.Vrai(chezWorker, "injoignable");
                Box.Ouverture o = directOuverture;
                if (ferme && depuis >= (chezWorker == null ? 1 : 3)) { renouvele = DateTime.Now; EssayerDirect(); continue; }
                if (o == null || (DateTime.Now - renouvele).TotalSeconds < Math.Min(EstPalworld ? 5 * 60 : 20 * 60, o.Duree / 2)) continue;
                renouvele = DateTime.Now;
                var toutes = new List<Box.Ouverture> { o };
                if (direct25565 != null) toutes.Add(direct25565);
                if (directBedrock != null) toutes.AddRange(directBedrock);
                bool refaire = false;
                foreach (var x in toutes)
                {
                    try
                    {
                        Box.Ouverture n = await Task.Run(() => ConnexionDirecte.Renouveler(x));
                        if (n != null && n.IpExterne != x.IpExterne) { x.IpExterne = n.IpExterne; refaire = true; }
                    }
                    catch (Exception ex) { Journal("[Appli] Ta box n'a pas redonné le port " + x.Externe + " (" + ex.Message + ")."); refaire = true; }
                }
                // Arrêté ou refermé pendant le renouvellement : rien ne doit rester ouvert.
                if (directOuverture != o) { foreach (var x in toutes) { var t = Task.Run(() => ConnexionDirecte.Fermer(x)); } continue; }
                if (refaire) EssayerDirect();
            }
        }
    }
}

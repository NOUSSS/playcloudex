// Ouvre un port de la box vers ce PC. Cloudex parle lui-même à la box : l'objet UPnP de Windows ne la trouve
// pas quand le réseau est classé « Public ». Dans l'ordre : UPnP, PCP, NAT-PMP, puis l'objet de Windows. Le
// port externe doit être exactement celui demandé : les potes tapent l'adresse avec, ou le SRV le donne.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;

namespace Cloudex
{
    static class Box
    {
        public const string Description = "Cloudex (connexion directe)";
        // Durée demandée en PCP / NAT-PMP (et en UPnP quand la box refuse un port sans fin) :
        // l'appli renouvelle bien avant (Renouveler).
        public const int Duree = 7200;
        public static int PortSsdp = 1900, PortPmp = 5351;   // changés seulement par les essais

        // Une ouverture réussie : de quoi la renouveler et la refermer avec la même méthode.
        public class Ouverture
        {
            public string Methode, Proto, IpLocale, Passerelle, IpExterne, ControleUpnp, ServiceUpnp;
            public int Externe, Interne;
            public int Duree = Box.Duree;   // accordée par la box (secondes)
            public byte[] Nonce;
        }

        // Passerelle de la carte réseau qui porte ipLocale (celle de la route par défaut).
        public static string Passerelle(string ipLocale)
        {
            foreach (var carte in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (carte.OperationalStatus != OperationalStatus.Up) continue;
                var p = carte.GetIPProperties();
                if (!p.UnicastAddresses.Any(a => a.Address.ToString() == ipLocale)) continue;
                foreach (var g in p.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                        return g.Address.ToString();
            }
            return null;
        }

        // Adresse qui n'est pas joignable depuis Internet : la box est elle-même derrière un autre
        // routeur, ou l'opérateur partage son IPv4 (CGNAT).
        public static bool Privee(string ip)
        {
            IPAddress a;
            if (!IPAddress.TryParse(ip, out a) || a.AddressFamily != AddressFamily.InterNetwork) return true;
            byte[] o = a.GetAddressBytes();
            return o[0] == 0 || o[0] == 10 || o[0] == 127 || (o[0] == 100 && o[1] >= 64 && o[1] < 128)
                || (o[0] == 169 && o[1] == 254) || (o[0] == 172 && o[1] >= 16 && o[1] < 32) || (o[0] == 192 && o[1] == 168)
                || o[0] >= 224;
        }

        // Ouvre proto (« TCP » ou « UDP ») externe → ipLocale:interne. Le message de l'exception est la
        // raison montrée à l'hôte : port-pris, ip, upnp (aucune méthode n'a marché).
        public static Ouverture Ouvrir(string proto, int externe, int interne, string ipLocale, string passerelle, Action<string> journal)
        {
            if (passerelle == null) passerelle = Passerelle(ipLocale);
            var methodes = new List<KeyValuePair<string, Func<Ouverture>>>();
            Task<bool> ecoute = null;
            if (passerelle != null)
            {
                // Pendant la recherche UPnP : une box muette n'est pas attendue trois fois.
                ecoute = Task.Run(() => EcoutePmp(ipLocale, passerelle));
                methodes.Add(new KeyValuePair<string, Func<Ouverture>>("UPnP", () => OuvrirUpnp(proto, externe, interne, ipLocale, passerelle, false)));
                methodes.Add(new KeyValuePair<string, Func<Ouverture>>("PCP", () => OuvrirPcp(proto, externe, interne, ipLocale, passerelle, null, ecoute.Result ? EssaisPmp : 2)));
                methodes.Add(new KeyValuePair<string, Func<Ouverture>>("NAT-PMP", () => OuvrirPmp(proto, externe, interne, ipLocale, passerelle)));
            }
            else if (journal != null) journal("passerelle introuvable");
            foreach (var m in methodes)
            {
                try
                {
                    if (m.Key == "NAT-PMP" && !ecoute.Result) throw new Exception("pas de réponse");
                    Ouverture o = m.Value();
                    if (Privee(o.IpExterne))
                    {
                        // La box a ouvert, mais elle-même n'est pas joignable : inutile de garder le port.
                        Fermer(o);
                        throw new InvalidOperationException("ip");
                    }
                    if (journal != null) journal(m.Key + " : port " + proto + " " + externe + " ouvert");
                    return o;
                }
                catch (Exception ex)
                {
                    if (journal != null) journal(m.Key + " : " + ex.Message);
                    // Le port mène déjà ailleurs, ou la box n'a pas d'IPv4 à elle : une autre méthode
                    // donnerait la même réponse.
                    if (ex is InvalidOperationException && (ex.Message == "port-pris" || ex.Message == "ip")) throw;
                }
            }
            throw new InvalidOperationException("upnp");
        }

        // Même port, même méthode : à refaire régulièrement (box redémarrée, durée PCP/NAT-PMP).
        public static Ouverture Renouveler(Ouverture o)
        {
            switch (o.Methode)
            {
                case "main": return o;   // redirection faite à la main par l'hôte : on n'y touche pas
                case "pcp": return OuvrirPcp(o.Proto, o.Externe, o.Interne, o.IpLocale, o.Passerelle, o.Nonce);
                case "nat-pmp": return OuvrirPmp(o.Proto, o.Externe, o.Interne, o.IpLocale, o.Passerelle);
                default: return OuvrirUpnp(o.Proto, o.Externe, o.Interne, o.IpLocale, o.Passerelle, true);
            }
        }

        public static void Fermer(Ouverture o)
        {
            if (o == null) return;
            try
            {
                int accordee;
                switch (o.Methode)
                {
                    case "pcp": EchangePcp(o.Proto, o.Externe, o.Interne, o.IpLocale, o.Passerelle, o.Nonce, 0); break;
                    case "nat-pmp": EchangePmp(o.Proto, o.Interne, 0, 0, o.IpLocale, o.Passerelle, out accordee); break;
                    case "upnp":
                        // Seulement si le port mène toujours à ce PC et vient de Cloudex.
                        var e = EntreeUpnp(o.ControleUpnp, o.ServiceUpnp, o.Proto, o.Externe);
                        if (e != null && e[0] == o.IpLocale && e[1] == Description)
                            Soap(o.ControleUpnp, o.ServiceUpnp, "DeletePortMapping", "NewRemoteHost", "", "NewExternalPort", o.Externe.ToString(), "NewProtocol", o.Proto);
                        break;
                }
            }
            catch { }
        }

        // ---------- UPnP (IGD) ----------

        static readonly string[] Recherches = {
            "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
            "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANIPConnection:2",
            "urn:schemas-upnp-org:service:WANPPPConnection:1" };

        // Adresses de description annoncées par la box. Un autre appareil de la maison (répéteur, deuxième routeur)
        // est laissé de côté : ouvrir chez lui ne servirait à rien.
        static List<string> Chercher(string ipLocale, string passerelle)
        {
            var trouvees = new List<string>();
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.Bind(new IPEndPoint(IPAddress.Parse(ipLocale), 0));
                var cibles = new List<IPEndPoint> { new IPEndPoint(IPAddress.Parse(passerelle), PortSsdp) };
                if (PortSsdp == 1900) cibles.Add(new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));
                foreach (var cible in cibles)
                    foreach (var st in Recherches)
                    {
                        string q = "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: " + st + "\r\n\r\n";
                        try { s.SendTo(Encoding.ASCII.GetBytes(q), cible); } catch { }
                    }
                var tampon = new byte[2048];
                DateTime fin = DateTime.UtcNow.AddMilliseconds(2500);
                while (DateTime.UtcNow < fin && trouvees.Count < 4)
                {
                    int reste = (int)(fin - DateTime.UtcNow).TotalMilliseconds;
                    if (reste <= 0 || !s.Poll(reste * 1000, SelectMode.SelectRead)) break;
                    EndPoint de = new IPEndPoint(IPAddress.Any, 0);
                    int n;
                    try { n = s.ReceiveFrom(tampon, ref de); } catch { continue; }
                    if (((IPEndPoint)de).Address.ToString() != passerelle) continue;
                    var m = Regex.Match(Encoding.ASCII.GetString(tampon, 0, n), @"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                    if (!m.Success || trouvees.Contains(m.Groups[1].Value)) continue;
                    Uri u;
                    if (!Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out u) || !DeLaBox(u, passerelle) || trouvees.Contains(u.ToString())) continue;
                    trouvees.Add(u.ToString());
                    fin = DateTime.UtcNow.AddMilliseconds(300);   // le temps d'une autre annonce de la box
                }
            }
            return trouvees;
        }

        static bool DeLaBox(Uri u, string passerelle) { return u.Scheme == "http" && u.Host == passerelle; }

        static HttpWebRequest Requete(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.Proxy = null;
            r.AllowAutoRedirect = false;
            r.Timeout = r.ReadWriteTimeout = 4000;
            return r;
        }

        // 512 Ko et 8 s au plus.
        static string Texte(WebResponse rep)
        {
            using (var f = rep.GetResponseStream())
            using (var m = new MemoryStream())
            {
                DateTime fin = DateTime.UtcNow.AddSeconds(8);
                var tampon = new byte[8192];
                int n;
                while ((n = f.Read(tampon, 0, tampon.Length)) > 0)
                {
                    m.Write(tampon, 0, n);
                    if (m.Length > 512 << 10 || DateTime.UtcNow > fin) throw new IOException("réponse trop longue");
                }
                m.Position = 0;
                using (var t = new StreamReader(m)) return t.ReadToEnd();
            }
        }

        static string Lire(string url)
        {
            using (var rep = Requete(url).GetResponse()) return Texte(rep);
        }

        static readonly Regex TypeService = new Regex(@"^urn:[A-Za-z0-9.-]+:service:WAN(IP|PPP)Connection:[0-9]+\z");

        // Services WANIPConnection / WANPPPConnection de la description : (contrôle, type).
        static List<string[]> Services(string adresse, string passerelle)
        {
            var doc = new XmlDocument { XmlResolver = null };
            string texte = Lire(adresse);
            Func<XmlReader> ouvrir = () => XmlReader.Create(new StringReader(texte), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            // InnerText descend d'un appel par niveau : une vraie description en a une dizaine.
            using (var x = ouvrir()) while (x.Read()) if (x.Depth > 32) throw new InvalidDataException("description trop profonde");
            using (var x = ouvrir()) doc.Load(x);
            Uri base_ = new Uri(adresse);
            var b = doc.GetElementsByTagName("URLBase");
            if (b.Count > 0 && !string.IsNullOrWhiteSpace(b[0].InnerText)) Uri.TryCreate(b[0].InnerText.Trim(), UriKind.Absolute, out base_);
            if (base_ == null) base_ = new Uri(adresse);
            var liste = new List<string[]>();
            foreach (XmlNode service in doc.GetElementsByTagName("service"))
            {
                string type = null, controle = null;
                foreach (XmlNode e in service.ChildNodes)
                {
                    if (e.LocalName == "serviceType") type = e.InnerText.Trim();
                    if (e.LocalName == "controlURL") controle = e.InnerText.Trim();
                }
                if (type == null || controle == null) continue;
                if (!TypeService.IsMatch(type)) continue;
                // URLBase d'un autre réseau : l'adresse de la description fait foi.
                Uri u = new[] { base_, new Uri(adresse) }.Select(x => new Uri(x, controle)).FirstOrDefault(x => DeLaBox(x, passerelle));
                if (u != null) liste.Add(new[] { u.ToString(), type });
                if (liste.Count == 8) break;
            }
            return liste;
        }

        class ErreurUpnp : Exception
        {
            public readonly int Code;
            public ErreurUpnp(int code, string texte) : base("UPnP " + code + " " + texte) { Code = code; }
        }

        // Appel SOAP ; rend les champs de la réponse. Une erreur UPnP lève ErreurUpnp avec son code.
        static Dictionary<string, string> Soap(string controle, string service, string action, params string[] champs)
        {
            var corps = new StringBuilder("<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:")
                .Append(action).Append(" xmlns:u=\"").Append(service).Append("\">");
            for (int i = 0; i + 1 < champs.Length; i += 2)
                corps.Append('<').Append(champs[i]).Append('>').Append(System.Security.SecurityElement.Escape(champs[i + 1])).Append("</").Append(champs[i]).Append('>');
            corps.Append("</u:").Append(action).Append("></s:Body></s:Envelope>");
            byte[] octets = Encoding.UTF8.GetBytes(corps.ToString());
            var r = Requete(controle);
            r.Method = "POST";
            r.ContentType = "text/xml; charset=\"utf-8\"";
            r.Headers["SOAPAction"] = "\"" + service + "#" + action + "\"";
            r.ContentLength = octets.Length;
            using (var f = r.GetRequestStream()) f.Write(octets, 0, octets.Length);
            string texte;
            try
            {
                using (var rep = r.GetResponse()) texte = Texte(rep);
            }
            catch (WebException ex)
            {
                if (ex.Response == null) throw;
                texte = Texte(ex.Response);
                var code = Regex.Match(texte, @"<(?:\w+:)?errorCode>\s*(\d+)");
                var desc = Regex.Match(texte, @"<(?:\w+:)?errorDescription>([^<]*)");
                throw new ErreurUpnp(code.Success ? int.Parse(code.Groups[1].Value) : 0, desc.Success ? desc.Groups[1].Value : ex.Message);
            }
            var champsRep = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(texte, @"<(New\w+)>([^<]*)</\1>"))
                champsRep[m.Groups[1].Value] = WebUtility.HtmlDecode(m.Groups[2].Value);
            return champsRep;
        }

        // (client interne, description) de l'entrée externe/proto, ou null si absente.
        static string[] EntreeUpnp(string controle, string service, string proto, int externe)
        {
            try
            {
                var e = Soap(controle, service, "GetSpecificPortMappingEntry", "NewRemoteHost", "", "NewExternalPort", externe.ToString(), "NewProtocol", proto);
                string client, desc;
                e.TryGetValue("NewInternalClient", out client);
                e.TryGetValue("NewPortMappingDescription", out desc);
                return new[] { client ?? "", desc ?? "" };
            }
            catch (ErreurUpnp) { return null; }   // 714 : pas d'entrée (certaines box répondent 402 ou 501)
        }

        // renouvellement : la redirection est la nôtre, quelle que soit la description que la box rend
        // (certaines la tronquent ou la perdent).
        static Ouverture OuvrirUpnp(string proto, int externe, int interne, string ipLocale, string passerelle, bool renouvellement)
        {
            var adresses = Chercher(ipLocale, passerelle);
            if (adresses.Count == 0) throw new Exception("pas de réponse à la recherche");
            Exception derniere = null;
            foreach (var adresse in adresses)
            {
                List<string[]> services;
                try { services = Services(adresse, passerelle); }
                catch (Exception ex) { derniere = ex; continue; }
                foreach (var s in services)
                {
                    string controle = s[0], service = s[1];
                    try
                    {
                        string ip;
                        Soap(controle, service, "GetExternalIPAddress").TryGetValue("NewExternalIPAddress", out ip);
                        // Connexion PPP inactive d'une box qui a les deux : son IP est vide.
                        if (string.IsNullOrEmpty(ip) || ip == "0.0.0.0") { derniere = new Exception("pas d'IP externe"); continue; }
                        if (Privee(ip)) throw new InvalidOperationException("ip");
                        var deja = EntreeUpnp(controle, service, proto, externe);
                        if (deja != null && deja[0] != "" && deja[0] != ipLocale) throw new InvalidOperationException("port-pris");
                        // Redirection faite à la main vers ce PC : on s'en sert sans la remplacer ni l'effacer.
                        if (!renouvellement && deja != null && deja[0] == ipLocale && deja[1] != Description)
                            return new Ouverture { Methode = "main", Proto = proto, Externe = externe, Interne = interne, IpLocale = ipLocale,
                                Passerelle = passerelle, IpExterne = ip };
                        Action<string> ajouter = duree => Soap(controle, service, "AddPortMapping", "NewRemoteHost", "", "NewExternalPort", externe.ToString(),
                            "NewProtocol", proto, "NewInternalPort", interne.ToString(), "NewInternalClient", ipLocale, "NewEnabled", "1",
                            "NewPortMappingDescription", Description, "NewLeaseDuration", duree);
                        // Durée limitée d'abord (l'appli renouvelle) : si Cloudex est tué, la box referme
                        // d'elle-même. 725 (OnlyPermanentLeasesSupported) ou autre refus : sans fin.
                        try { ajouter(Duree.ToString()); }
                        catch (ErreurUpnp ex)
                        {
                            if (ex.Code == 718) throw new InvalidOperationException("port-pris");
                            try { ajouter("0"); }
                            catch (ErreurUpnp ex2)
                            {
                                if (ex2.Code == 718) throw new InvalidOperationException("port-pris");
                                throw;
                            }
                        }
                        return new Ouverture { Methode = "upnp", Proto = proto, Externe = externe, Interne = interne, IpLocale = ipLocale,
                            Passerelle = passerelle, IpExterne = ip, ControleUpnp = controle, ServiceUpnp = service };
                    }
                    catch (InvalidOperationException) { throw; }
                    catch (Exception ex) { derniere = ex; }
                }
            }
            throw derniere ?? new Exception("pas de service de redirection");
        }

        // ---------- PCP (RFC 6887) et NAT-PMP (RFC 6886), port 5351 de la passerelle ----------

        const int EssaisPmp = 4;

        // Envoie et attend la réponse (délais 250 ms, 500, 1 s, 2 s comme le veut la RFC, en plus court). aussi : une seconde
        // requête, envoyée avec la première.
        static byte[] Echange(byte[] requete, string ipLocale, string passerelle, Func<byte[], int, bool> valide, int essais = EssaisPmp, byte[] aussi = null)
        {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.Bind(new IPEndPoint(IPAddress.Parse(ipLocale), 0));
                var cible = new IPEndPoint(IPAddress.Parse(passerelle), PortPmp);
                var tampon = new byte[1100];
                int attente = 250;
                for (int essai = 0; essai < essais; essai++, attente *= 2)
                {
                    try { s.SendTo(requete, cible); if (aussi != null) s.SendTo(aussi, cible); }
                    catch (SocketException) { return null; }
                    DateTime fin = DateTime.UtcNow.AddMilliseconds(attente);
                    while (DateTime.UtcNow < fin)
                    {
                        int reste = (int)(fin - DateTime.UtcNow).TotalMilliseconds;
                        if (reste <= 0 || !s.Poll(reste * 1000, SelectMode.SelectRead)) break;
                        EndPoint de = new IPEndPoint(IPAddress.Any, 0);
                        int n;
                        try { n = s.ReceiveFrom(tampon, ref de); }
                        catch (SocketException) { return null; }   // ICMP « port fermé » : rien n'écoute
                        if (!((IPEndPoint)de).Address.ToString().Equals(passerelle)) continue;
                        if (valide(tampon, n)) return tampon.Take(n).ToArray();
                    }
                }
            }
            return null;
        }

        // La box parle-t-elle PCP ou NAT-PMP ? Deux questions qui n'ouvrent rien : son annonce (PCP) et son adresse (NAT-PMP).
        static bool EcoutePmp(string ipLocale, string passerelle)
        {
            var annonce = new byte[24];
            annonce[0] = 2;
            annonce[18] = annonce[19] = 0xFF;
            Array.Copy(IPAddress.Parse(ipLocale).GetAddressBytes(), 0, annonce, 20, 4);
            return Echange(new byte[] { 0, 0 }, ipLocale, passerelle, (b, n) => true, EssaisPmp, annonce) != null;
        }

        static int Lire16(byte[] b, int i) { return (b[i] << 8) | b[i + 1]; }
        static void Ecrire16(byte[] b, int i, int v) { b[i] = (byte)(v >> 8); b[i + 1] = (byte)v; }
        static void Ecrire32(byte[] b, int i, uint v) { b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v; }

        // Rend le port externe obtenu et l'IP externe ; lève si la passerelle refuse.
        static int[] EchangePcp(string proto, int externe, int interne, string ipLocale, string passerelle, byte[] nonce, uint duree, int essais = EssaisPmp)
        {
            var q = new byte[60];
            q[0] = 2; q[1] = 1;   // version 2, MAP
            Ecrire32(q, 4, duree);
            q[18] = q[19] = 0xFF;
            Array.Copy(IPAddress.Parse(ipLocale).GetAddressBytes(), 0, q, 20, 4);
            Array.Copy(nonce, 0, q, 24, 12);
            q[36] = (byte)(proto == "UDP" ? 17 : 6);
            Ecrire16(q, 40, interne);
            Ecrire16(q, 42, externe);
            q[54] = q[55] = 0xFF;   // IP externe suggérée : ::ffff:0.0.0.0 (aucune)
            byte[] r = Echange(q, ipLocale, passerelle, (b, n) => n >= 2 && (b[0] == 0 || (n >= 60 && b[0] == 2 && b[1] == 0x81 && b.Skip(24).Take(12).SequenceEqual(nonce))), essais);
            if (r == null) throw new Exception("pas de réponse");
            if (r[0] == 0) throw new Exception("la box ne parle que NAT-PMP");
            if (r[3] != 0) throw new Exception("refusé (code " + r[3] + ")");
            return new[] { Lire16(r, 42), r[56], r[57], r[58], r[59], (int)Math.Min(int.MaxValue, ((uint)r[4] << 24) | ((uint)r[5] << 16) | ((uint)r[6] << 8) | r[7]) };
        }

        // Tiré au hasard une fois, gardé sur ce PC (hors du monde).
        static string secret;
        static readonly object verrouSecret = new object();
        static string Secret()
        {
            lock (verrouSecret)
            {
                if (secret != null) return secret;
                string f = Path.Combine(Chemins.App, "box.txt");
                try { secret = File.ReadAllText(f).Trim(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (secret != null && secret.Length == 32) return secret;
                var octets = new byte[16];
                using (var g = RandomNumberGenerator.Create()) g.GetBytes(octets);
                secret = Nuage.Hex(octets);
                try { File.WriteAllText(f, secret); }
                catch (IOException) { }   // vaut alors pour ce lancement de l'appli
                catch (UnauthorizedAccessException) { }
                return secret;
            }
        }

        static Ouverture OuvrirPcp(string proto, int externe, int interne, string ipLocale, string passerelle, byte[] nonce, int essais = EssaisPmp)
        {
            // Nonce tiré du secret de ce PC et du port, toujours le même : après un plantage de l'appli, la box
            // accepte de redonner le port encore réservé (elle refuse un nonce différent, RFC 6887 §11.3).
            if (nonce == null)
                using (var h = SHA256.Create())
                    nonce = h.ComputeHash(Encoding.UTF8.GetBytes("cloudex|" + Secret() + "|" + ipLocale + "|" + proto + "|" + interne)).Take(12).ToArray();
            int[] r = EchangePcp(proto, externe, interne, ipLocale, passerelle, nonce, Duree, essais);
            var o = new Ouverture { Methode = "pcp", Proto = proto, Externe = r[0], Interne = interne, IpLocale = ipLocale, Passerelle = passerelle,
                Nonce = nonce, IpExterne = r[1] + "." + r[2] + "." + r[3] + "." + r[4], Duree = r[5] };
            if (r[0] != externe) { Fermer(o); throw new InvalidOperationException("port-pris"); }
            return o;
        }

        // NAT-PMP : rend le port externe obtenu.
        static int EchangePmp(string proto, int interne, int externe, uint duree, string ipLocale, string passerelle, out int accordee)
        {
            var q = new byte[12];
            q[1] = (byte)(proto == "UDP" ? 1 : 2);
            Ecrire16(q, 4, interne);
            Ecrire16(q, 6, externe);
            Ecrire32(q, 8, duree);
            byte op = (byte)(128 + q[1]);
            byte[] r = Echange(q, ipLocale, passerelle, (b, n) => n >= 16 && b[0] == 0 && b[1] == op && Lire16(b, 8) == interne);
            if (r == null) throw new Exception("pas de réponse");
            int code = Lire16(r, 2);
            if (code != 0) throw new Exception("refusé (code " + code + ")");
            accordee = (int)Math.Min(int.MaxValue, ((uint)r[12] << 24) | ((uint)r[13] << 16) | ((uint)r[14] << 8) | r[15]);
            return Lire16(r, 10);
        }

        static Ouverture OuvrirPmp(string proto, int externe, int interne, string ipLocale, string passerelle)
        {
            byte[] r = Echange(new byte[] { 0, 0 }, ipLocale, passerelle, (b, n) => n >= 12 && b[0] == 0 && b[1] == 128);
            if (r == null) throw new Exception("pas de réponse");
            if (Lire16(r, 2) != 0) throw new Exception("refusé (code " + Lire16(r, 2) + ")");
            string ip = r[8] + "." + r[9] + "." + r[10] + "." + r[11];
            int accordee;
            int obtenu = EchangePmp(proto, interne, externe, Duree, ipLocale, passerelle, out accordee);
            var o = new Ouverture { Methode = "nat-pmp", Proto = proto, Externe = obtenu, Interne = interne, IpLocale = ipLocale, Passerelle = passerelle, IpExterne = ip, Duree = accordee };
            if (obtenu != externe) { Fermer(o); throw new InvalidOperationException("port-pris"); }
            return o;
        }
    }
}
